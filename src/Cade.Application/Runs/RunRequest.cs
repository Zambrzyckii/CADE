using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public abstract record RunRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch);
