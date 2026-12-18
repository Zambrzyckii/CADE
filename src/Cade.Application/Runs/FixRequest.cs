using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record FixRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, FixInput Fix, int Round)
    : RunRequest(Spec, Repository, BaseBranch);
