using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Outbox;

public abstract record OutboxWriteResult
{
    /// <summary>Count is the number of actions that were new, and 0 when every key already existed.</summary>
    public sealed record Written(int Count) : OutboxWriteResult;

    public sealed record TaskMovedOn(TaskState Current) : OutboxWriteResult;
}
