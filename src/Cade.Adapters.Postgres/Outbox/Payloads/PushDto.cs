using Cade.Application.Outbox.PullRequests;
using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal sealed record PushDto(
    string Repository, string Workspace, string Branch, string BaseCommit, string Commit, bool FastForwardOnly = false)
{
    public static PushDto From(PushBranchPayload payload) => new(
        Repository: payload.Repository.ToString(),
        Workspace: payload.Workspace.Value,
        Branch: payload.Branch.Value,
        BaseCommit: payload.BaseCommit.Value,
        Commit: payload.Commit.Value,
        FastForwardOnly: payload.Mode == PushMode.FastForward);

    public PushBranchPayload ToPayload() => new(
        Repository: RepositoryId.Parse(Repository),
        Workspace: WorkspaceLocation.Parse(Workspace),
        Branch: AgentBranch.Parse(Branch),
        BaseCommit: CommitId.Parse(BaseCommit),
        Commit: CommitId.Parse(Commit),
        Mode: FastForwardOnly ? PushMode.FastForward : PushMode.Force);
}
