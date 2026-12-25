using Cade.Application.Workspaces;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public abstract record RunRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch)
{
    // The number of the run among the runs of its kind in the attempt, which RunId.For puts in the run id.
    public virtual int Sequence => 1;

    // The attempt of the task that owns the run, or null for the run of a job.
    public virtual int? Attempt => null;

    // The job that owns the run, or null for the run of a task. The spec of a job's run comes from JobSpecs.
    public virtual JobKey? Job => null;

    // Where CreateWorkspaceStep starts the workspace of the run, or null for a request whose kind has no workspace.
    public abstract WorkspaceOrigin? Origin { get; }
}
