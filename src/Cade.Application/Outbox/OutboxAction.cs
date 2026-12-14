namespace Cade.Application.Outbox;

public sealed record OutboxAction(
    long Id, long? TaskId, int? Attempt, int Seq, OutboxActionType Type, string IdempotencyKey, object Payload,
    int Attempts, int MaxAttempts, long? IssueId);
