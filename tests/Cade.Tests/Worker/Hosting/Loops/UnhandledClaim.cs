using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Ports.Tasks;

namespace Cade.Tests.Worker.Hosting.Loops;

internal sealed class UnhandledClaim(int id) : IOutboxClaim
{
    public OutboxAction Action { get; } = new(
        Id: id,
        TaskKey: null,
        Attempt: null,
        Seq: id,
        Type: OutboxActionType.PostComment,
        IdempotencyKey: "unhandled",
        Payload: new object(),
        Tries: 0,
        MaxTries: 5,
        IssueKey: null,
        FindingKey: null);

    public Task<IReadOnlyList<PushBranchPayload>> CompleteAsync(OutboxResult result, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task FailAsync(string error, TimeSpan? retryAfter, CancellationToken ct) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
