using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record RunRequest(RunKind Kind, TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch)
{
    public FixInput? Fix { get; init; }

    // Only a Fix request may carry it, and never together with Fix. The run starts at the open pull request's branch.
    public ContinueInput? Continue { get; init; }

    public ReviewInput? Review { get; init; }

    public int Sequence { get; init; } = 1;
}
