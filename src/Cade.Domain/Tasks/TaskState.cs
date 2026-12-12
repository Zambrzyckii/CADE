namespace Cade.Domain.Tasks;

// TaskState, not TaskStatus, because System.Threading.Tasks.TaskStatus is in the implicit usings.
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
