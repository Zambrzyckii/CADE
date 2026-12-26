using Cade.Application.Workspaces;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public abstract record RunRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch)
{
    // The number of the run among the runs of its kind in the attempt, which is part of the run id.
    public virtual int Sequence => 1;

    // Null for the run of a job.
    public virtual int? Attempt => null;

    // Null for the run of a task.
    public virtual JobKey? Job => null;

    // Null for a request whose kind has no workspace.
    public abstract WorkspaceOrigin? Origin { get; }
}
