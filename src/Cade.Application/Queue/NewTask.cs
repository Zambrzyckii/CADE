using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record NewTask(
    TaskSource Source, string ExternalId, TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, int Priority);
