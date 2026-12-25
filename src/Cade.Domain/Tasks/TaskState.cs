namespace Cade.Domain.Tasks;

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
