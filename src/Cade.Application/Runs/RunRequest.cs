using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record RunRequest(RunKind Kind, TaskSpec Task, RepositoryId Repository, BranchName BaseBranch)
{
    public FixInput? Fix { get; init; }

    public ReviewInput? Review { get; init; }

    public int Sequence { get; init; } = 1;
}
