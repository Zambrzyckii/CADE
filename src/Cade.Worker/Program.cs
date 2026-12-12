using System.Runtime.InteropServices;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local.Harness;
using Cade.Adapters.Local.Runs;
using Cade.Adapters.Local.Secrets;
using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Adapters.Local.Workspaces;
using Cade.Application;
using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Secrets;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;
using Cade.Worker.CommandLine;
using Cade.Worker.Config;
using Docker.DotNet;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

const string Usage = "usage: cade run-once --repo <owner/name> --task <file> --base <branch>";

var parsed = ParseRunOnce(args);
if (parsed is not { } request)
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
    var task = TaskFile.Read(request.TaskFilePath);
    var repository = RepositoryId.Parse(request.Repo);
    var baseBranch = BranchName.Parse(request.BaseBranch);

    var builder = Host.CreateApplicationBuilder(
        new HostApplicationBuilderSettings { Args = args, ContentRootPath = AppContext.BaseDirectory });
    var options = new CadeOptions();
    builder.Configuration.GetSection("Cade").Bind(options);
    var environment = Environment.GetEnvironmentVariables()
        .Cast<System.Collections.DictionaryEntry>()
        .ToDictionary(e => (string)e.Key, e => (string?)e.Value);
    var layout = StorageLayout.Resolve(new StorageOptions { DataRoot = options.DataRoot, SecretsFile = options.SecretsFile }, environment);
    var harnessLayout = new HarnessLayout(new HarnessOptions { Path = options.HarnessPath }.ResolvePath(Directory.GetCurrentDirectory()));

    using var docker = new DockerClientBuilder().Build();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddCadeApplication();
    services.AddSingleton(Options.Create(new AgentOptions
    {
        Model = options.Model,
        MaxTurns = options.MaxTurns,
        MaxBudgetUsd = options.MaxBudgetUsd,
        TimeoutSeconds = options.TimeoutSeconds
    }));
    services.AddSingleton(Options.Create(new SandboxOptions
    {
        Image = options.Image,
        MemoryBytes = options.MemoryBytes,
        Cpus = options.Cpus
    }));
    services.AddRequiredSecret(ClaudeCodeSecretKeys.OAuthToken).AddRequiredSecret(GitHubSecretKeys.Token);
    services.AddSingleton<ISecretStore>(
        provider => new SecretsFileStore(layout.SecretsFile, provider.GetServices<RequiredSecret>()));
    services.AddSingleton<IHarness>(new GitHarness(harnessLayout));
    services.AddSingleton<ICommitAuthorSource>(new GitConfigCommitAuthor(harnessLayout));
    services.AddSingleton<IWorkspaceStore>(new GitWorkspaceStore(layout));
    services.AddSingleton<IWorkspaceGit>(new GitWorkspaceGit());
    services.AddSingleton<IRunOutputStore>(new FileRunOutputStore(new RunDirectoryLayout(layout.Runs)));
    services.AddSingleton<IRunRecordStore>(new FileRunRecordStore(new RunDirectoryLayout(layout.Runs)));
    services.AddSingleton<IAgentCli>(new ClaudeCodeCli());
    services.AddSingleton<ISandboxRuntime>(
        new DockerSandboxRuntime(docker, Options.Create(new DockerSandboxOptions { Network = options.Network, ProxyUrl = options.ProxyUrl })));
    services.AddSingleton<IRepositoryHost>(
        new GitHubRepositoryHost(Options.Create(new GitHubOptions { CloneUrlTemplate = options.CloneUrlTemplate })));

    await using var provider = services.BuildServiceProvider();
    var report = await provider.GetRequiredService<RunService>().RunAsync(
        new RunRequest(task, repository, baseBranch), cancellation.Token);

    if (report.RetainedWorkspace is { GitMetadata: GitMetadataState.StillPresent } kept)
    {
        Console.Error.WriteLine(
            $"warning: the kept workspace '{kept.Location.Value}' still has a .git entry. Never run git or open a git-aware tool there.");
    }

    Console.WriteLine($"outcome: {report.Outcome}");
    if (report.PullRequest is not null)
    {
        Console.WriteLine($"pull request: {report.PullRequest}");
    }

    Console.WriteLine($"record: {report.RecordLocation}");
    return report.Outcome.IsSuccess ? 0 : 1;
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

static (string Repo, string TaskFilePath, string BaseBranch)? ParseRunOnce(string[] args)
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

    return (values["--repo"], values["--task"], values["--base"]);
}
