namespace Cade.Domain.Tasks.Lifecycle;

public enum TaskState
{
    Queued,
    Running,
    Verifying,
    Reviewing,
    Fixing,
    Gated,
    AwaitingDecision,
    AwaitingAnswer,
    Delivering,
    Delivered,
    NeedsHuman,
    Closed,
}
