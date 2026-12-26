using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Application.Workspaces;

public abstract record WorkspaceOrigin
{
    public sealed record FromBase : WorkspaceOrigin;

    /// <summary>The agent branch in the orchestrator's git directory of Source must be at Commit.</summary>
    public sealed record FromWorkspace(Workspace Source, CommitId Commit) : WorkspaceOrigin;

    /// <summary>Starts the new workspace at the agent branch as the mirror holds it, which must contain LastPushed.</summary>
    public sealed record FromBranch(CommitId LastPushed) : WorkspaceOrigin;
}
