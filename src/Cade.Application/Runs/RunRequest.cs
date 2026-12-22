using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public abstract record RunRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch)
{
    // The number of the run among the runs of its kind in the attempt, which RunId.For puts in the run id.
    public virtual int Sequence => 1;

    // Where CreateWorkspaceStep starts the workspace of the run, or null for a request whose kind has no workspace.
    public abstract WorkspaceOrigin? Origin { get; }
}
