using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Domain.Runs.Record;

/// <summary>
/// Job is null for the run of a task.
/// For the run of a job, Task is the id of the spec CADE wrote and names no stored task.
/// </summary>
public sealed record RunIdentity(
    RunId Run, TaskId Task, RepositoryId Repository, BranchName BaseBranch, CommitId? BaseCommit, RunKind Kind,
    JobKey? Job = null, int? Attempt = null);
