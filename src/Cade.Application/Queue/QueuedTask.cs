using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record QueuedTask(TaskKey Key, TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch)
{
    public IssueNumber? Issue { get; init; }

    public IReadOnlyList<string> Labels { get; init; } = [];

    public AttemptStart Start { get; init; } = new AttemptStart.Fresh();

    public ContinuationSource Source { get; init; }

    public int SplitRejections { get; init; }
}
