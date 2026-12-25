using Cade.Domain.Findings;
using Cade.Domain.Tasks;

namespace Cade.Application.Outbox.Dispatch;

public sealed record OutboxAction(
    long Id, TaskKey? TaskKey, int? Attempt, int Seq, OutboxActionType Type, string IdempotencyKey, object Payload,
    int Tries, int MaxTries, IssueKey? IssueKey, FindingKey? FindingKey, string? TraceParent = null);
