using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record RunRequest(TaskSpec Task, RepositoryId Repository, BranchName BaseBranch);
