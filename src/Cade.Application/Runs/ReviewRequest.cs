using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record ReviewRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, ReviewInput Review, int Round)
    : RunRequest(Spec, Repository, BaseBranch);
