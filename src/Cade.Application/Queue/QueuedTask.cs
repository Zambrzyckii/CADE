using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record QueuedTask(long Id, TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch);
