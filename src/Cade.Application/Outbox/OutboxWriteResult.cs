using Cade.Domain.Tasks;

namespace Cade.Application.Outbox;

public abstract record OutboxWriteResult
{
    // Count is the number of rows inserted, 0 when every key already existed.
    public sealed record Written(int Count) : OutboxWriteResult;

    public sealed record TaskMovedOn(TaskState Current) : OutboxWriteResult;
}
