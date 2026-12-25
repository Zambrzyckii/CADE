using System.Runtime.Versioning;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Support.Workspaces;

[SupportedOSPlatform("linux")]
internal static class CommittedWorkspace
{
    public static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    public static async Task<(Workspace Workspace, CommitId Commit)> CreateAsync(
        IServiceProvider services, string file, string content, CancellationToken ct)
    {
        var task = SampleRun.Task();
        var host = services.GetRequiredService<IRepositoryHost>();
        var workspace = await services.GetRequiredService<IWorkspaceStore>().CreateAsync(
            new WorkspaceRequest(
                Run: RunId.For(task.Id, RunScenario.Now),
                Repository: Repository,
                CloneUrl: host.CloneUrl(Repository),
                BaseBranch: BranchName.Parse("main"),
                Branch: AgentBranch.For(task.Id),
                Origin: new WorkspaceOrigin.FromBase()),
            ct);
        File.WriteAllText(Path.Combine(workspace.Location.Value, file), content);
        var commit = services.GetRequiredService<IWorkspaceGit>().CommitChanges(
            workspace, task.Title, services.GetRequiredService<ICommitAuthorSource>().Read(), RunScenario.Now);
        return (workspace, commit ?? throw new InvalidOperationException("The workspace has no change to commit."));
    }
}
