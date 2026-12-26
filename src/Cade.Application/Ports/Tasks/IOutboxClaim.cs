using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.PullRequests;

namespace Cade.Application.Ports.Tasks;

// Dispose without CompleteAsync or FailAsync leaves the action pending with its attempts unchanged.
public interface IOutboxClaim : IAsyncDisposable
{
    OutboxAction Action { get; }

    // Returns the push payloads of the attempt when the task became delivered, else an empty list.
    Task<IReadOnlyList<PushBranchPayload>> CompleteAsync(OutboxResult result, CancellationToken ct);

    // A null retryAfter fails the action for good and skips every pending action of the same task and attempt.
    Task FailAsync(string error, TimeSpan? retryAfter, CancellationToken ct);
}
