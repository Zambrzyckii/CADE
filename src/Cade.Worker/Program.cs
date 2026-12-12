using System.Runtime.InteropServices;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local.Harness;
using Cade.Adapters.Local.Secrets;
using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Adapters.Local.Workspaces;
using Cade.Application.Sandbox;
using Cade.Domain.Repositories;
using Cade.Worker.Config;
using Cade.Worker.Delivery;
using Cade.Worker.Git;
using Cade.Worker.Runs;
using Docker.DotNet;
using LibGit2Sharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

const string Usage = "usage: cade run-once --repo <owner/name> --task <file> --base <branch>";

var request = ParseRunOnce(args);
if (request is null)
{
    Console.Error.WriteLine(Usage);
    return 2;
}

using var cancellation = new CancellationTokenSource();
void Cancel()
{
    try
    {
        cancellation.Cancel();
    }
    catch (ObjectDisposedException)
    {
    }
}

ConsoleCancelEventHandler onCancelKey = (_, e) =>
{
    e.Cancel = true;
    Cancel();
};
Console.CancelKeyPress += onCancelKey;
var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
{
    context.Cancel = true;
    Cancel();
});

try
{
    var builder = Host.CreateApplicationBuilder(
        new HostApplicationBuilderSettings { Args = args, ContentRootPath = AppContext.BaseDirectory });
    var options = new CadeOptions();
    builder.Configuration.GetSection("Cade").Bind(options);
    var environment = Environment.GetEnvironmentVariables()
        .Cast<System.Collections.DictionaryEntry>()
        .ToDictionary(e => (string)e.Key, e => (string?)e.Value);
    var layout = StorageLayout.Resolve(new StorageOptions { DataRoot = options.DataRoot, SecretsFile = options.SecretsFile }, environment);
    var harness = new HarnessLocation(new HarnessOptions { Path = options.HarnessPath }.ResolvePath(Directory.GetCurrentDirectory()));

    using var docker = new DockerClientBuilder().Build();
    var context = new RunOnceContext(
        options,
        layout,
        harness,
        new GitWorkspaceStore(layout),
        new GitWorkspaceGit(),
        new SecretsFileStore(layout.SecretsFile, [new(ClaudeCodeSecretKeys.OAuthToken), new(GitHubSecretKeys.Token)]),
        new DockerSandboxRuntime(docker, Options.Create(new DockerSandboxOptions { Network = options.Network, ProxyUrl = options.ProxyUrl })),
        token => new GitHubPullRequestOpener(token),
        () =>
        {
            var identity = GitIdentity.Read(
                Repository.Discover(harness.Value) ?? throw new InvalidOperationException($"'{harness.Value}' is not inside a git repository."),
                TimeProvider.System.GetUtcNow());
            return new CommitAuthor(identity.Name, identity.Email);
        },
        TimeProvider.System);

    var record = await new RunOnce(context).ExecuteAsync(request, cancellation.Token);

    var keptWorkspace = Path.Combine(layout.Workspaces, record.RunId);
    if (record.Outcome is not (RunOutcome.PullRequestOpened or RunOutcome.NoChanges)
        && Directory.Exists(keptWorkspace)
        && WorkspaceRetention.HasGitEntry(keptWorkspace))
    {
        Console.Error.WriteLine(
            $"warning: the kept workspace '{keptWorkspace}' still has a .git entry. Never run git or open a git-aware tool there.");
    }

    Console.WriteLine($"outcome: {record.Outcome}");
    if (record.PullRequest is not null)
    {
        Console.WriteLine($"pull request: {record.PullRequest}");
    }

    Console.WriteLine($"record: {Path.Combine(layout.Runs, record.RunId, RunRecordStore.FileName)}");
    return record.Outcome is RunOutcome.PullRequestOpened or RunOutcome.NoChanges ? 0 : 1;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.Message);
    return 3;
}
finally
{
    Console.CancelKeyPress -= onCancelKey;
    terminate.Dispose();
}

static RunOnceRequest? ParseRunOnce(string[] args)
{
    if (args.Length != 7 || args[0] != "run-once")
    {
        return null;
    }

    var values = new Dictionary<string, string>();
    for (var i = 1; i < args.Length; i += 2)
    {
        if (args[i] is not ("--repo" or "--task" or "--base") || !values.TryAdd(args[i], args[i + 1]))
        {
            return null;
        }
    }

    return new RunOnceRequest(values["--repo"], values["--task"], values["--base"]);
}
