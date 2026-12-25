using Cade.Application.Outbox;

namespace Cade.Application.Ports;

/// <summary>
/// Holds the action in one open transaction until <see cref="CompleteAsync"/>, <see cref="FailAsync"/> or dispose.
/// Dispose without either rolls back, so the action stays pending with its attempts unchanged.
/// </summary>
public interface IOutboxClaim : IAsyncDisposable
{
    OutboxAction Action { get; }

    /// <summary>
    /// Marks the action done, records what it did and commits.
    /// A push records the pushed commit on the task, and a pull request its number, its url and that it is open.
    /// A created issue is recorded and linked with the finding it was filed for.
    /// A Delivering task whose actions are all settled becomes Delivered.
    /// Returns the push payloads of the attempt when the task became Delivered, else an empty list.
    /// </summary>
    Task<IReadOnlyList<PushBranchPayload>> CompleteAsync(OutboxResult result, CancellationToken ct);

    /// <summary>
    /// Counts the attempt, keeps the error and commits.
    /// With retryAfter the action stays pending until then.
    /// Without it the action is failed and every pending action of the same task and attempt is skipped.
    /// A Delivering task then becomes NeedsHuman.
    /// So does an epic in AwaitingDecision when the action is the comment with its split proposal.
    /// </summary>
    Task FailAsync(string error, TimeSpan? retryAfter, CancellationToken ct);
}
