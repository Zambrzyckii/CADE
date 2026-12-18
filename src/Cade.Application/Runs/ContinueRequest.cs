using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record ContinueRequest(
    TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, ContinueInput Continue, int Round)
    : RunRequest(Spec, Repository, BaseBranch);
