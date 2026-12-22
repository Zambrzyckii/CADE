using Cade.Application.Outbox;

namespace Cade.Application.Ports;

// Holds the open transaction and the row lock until Complete, Fail or dispose. Dispose without either rolls back, so the
// action stays pending with its attempts unchanged.
public interface IOutboxClaim : IAsyncDisposable
{
    OutboxAction Action { get; }

    // Marks the action done and records what it did on the task, a push as pushed_sha and a pull request as its number,
    // url and merge state open. A created issue becomes an issues row, linked with the finding it was filed for. A
    // delivering task whose actions are all settled becomes delivered. Commits. Returns the push payloads of the task's
    // attempt when the task became delivered, else an empty list.
    Task<IReadOnlyList<PushBranchPayload>> CompleteAsync(OutboxResult result, CancellationToken ct);

    // Counts the attempt and keeps the error. With retryAfter the action stays pending until then. Without it the action
    // is failed, every pending action of the same task and attempt is skipped, and a delivering task becomes needs_human.
    // So does an epic in awaiting_decision when the action is the comment with its split proposal. Commits.
    Task FailAsync(string error, TimeSpan? retryAfter, CancellationToken ct);
}
