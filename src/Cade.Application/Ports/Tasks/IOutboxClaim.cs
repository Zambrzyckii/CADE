using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.PullRequests;

namespace Cade.Application.Ports.Tasks;

/// <summary>
/// Dispose without <see cref="CompleteAsync"/> or <see cref="FailAsync"/> leaves the action pending with its attempts unchanged.
/// </summary>
public interface IOutboxClaim : IAsyncDisposable
{
    OutboxAction Action { get; }

    /// <summary>Returns the push payloads of the attempt when the task became delivered, else an empty list.</summary>
    Task<IReadOnlyList<PushBranchPayload>> CompleteAsync(OutboxResult result, CancellationToken ct);

    /// <summary>
    /// A null retryAfter fails the action for good and skips every pending action of the same task and attempt.
    /// </summary>
    Task FailAsync(string error, TimeSpan? retryAfter, CancellationToken ct);
}
