using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Application.Workspaces;

public abstract record WorkspaceOrigin
{
    public sealed record FromBase : WorkspaceOrigin;

    // Start the new workspace at Commit, held by the orchestrator git directory of Source, instead of at the base.
    public sealed record FromWorkspace(Workspace Source, CommitId Commit) : WorkspaceOrigin;

    // Start the new workspace at the agent branch as the mirror holds it, which must contain LastPushed.
    public sealed record FromBranch(CommitId LastPushed) : WorkspaceOrigin;
}
