using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.Workspaces;
using Cade.Application.Delivery;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Support;

internal static class TestStorage
{
    public static readonly RunId DefaultRun = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    public static StorageLayout Under(string dataRoot) =>
        StorageLayout.Resolve(
            new StorageOptions
            {
                DataRoot = dataRoot,
                SecretsFile = Path.Combine(dataRoot, "secrets.env"),
                PostgresEnvFile = Path.Combine(dataRoot, "postgres.env"),
            },
            new Dictionary<string, string?>());

    public static WorkspaceRequest RequestFor(
        string sourcePath, RunId? run = null, WorkspaceStart? start = null, PullRequestStart? pullRequest = null) => new(
        run ?? DefaultRun,
        RepositoryId.Parse("acme/widgets"),
        RemoteUrl.Parse(sourcePath),
        BranchName.Parse("main"),
        AgentBranch.Parse("agent/t1"),
        start,
        pullRequest);

    public static Workspace CreateWorkspace(string dataRoot, string sourcePath, RunId? run = null) =>
        new GitWorkspaceStore(Under(dataRoot)).CreateAsync(RequestFor(sourcePath, run), CancellationToken.None).GetAwaiter().GetResult();
}
