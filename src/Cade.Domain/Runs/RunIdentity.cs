using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Domain.Runs;

public sealed record RunIdentity(
    RunId Run, TaskId Task, RepositoryId Repository, BranchName BaseBranch, CommitId? BaseCommit, RunKind Kind);
