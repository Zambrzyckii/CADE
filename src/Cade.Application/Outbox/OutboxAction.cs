namespace Cade.Application.Outbox;

public sealed record OutboxAction(
    long Id, long? TaskId, int? Attempt, int Seq, OutboxActionType Type, string IdempotencyKey, object Payload,
    int Tries, int MaxTries, long? IssueId);
