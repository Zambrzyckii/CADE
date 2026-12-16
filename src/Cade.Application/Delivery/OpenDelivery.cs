using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

public sealed record OpenDelivery(long TaskId, TaskId Task, RepositoryId Repository, int PullRequestNumber, CommitId PushedCommit)
{
    public TaskState State { get; init; }

    public int Attempt { get; init; }

    public DateTimeOffset StateSince { get; init; }
}
