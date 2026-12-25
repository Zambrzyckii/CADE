using Cade.Application.Workspaces;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public abstract record RunRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch)
{
    /// <summary>The number of the run among the runs of its kind in the attempt, which RunId.For puts in the run id.</summary>
    public virtual int Sequence => 1;

    /// <summary>Null for the run of a job.</summary>
    public virtual int? Attempt => null;

    /// <summary>Null for the run of a task.</summary>
    public virtual JobKey? Job => null;

    /// <summary>Where the workspace of the run starts, or null for a request whose kind has no workspace.</summary>
    public abstract WorkspaceOrigin? Origin { get; }
}
