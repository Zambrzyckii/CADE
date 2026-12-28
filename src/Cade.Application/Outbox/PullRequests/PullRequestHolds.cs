using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Outbox.PullRequests;

public static class PullRequestHolds
{
    public static bool HeldByCade(TaskState? state) =>
        state is { } known && (known is TaskState.Queued or TaskState.Delivering || known.IsLeased);
}
