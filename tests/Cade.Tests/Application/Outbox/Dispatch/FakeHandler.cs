using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Domain.Secrets;

namespace Cade.Tests.Application.Outbox.Dispatch;

internal sealed class FakeHandler(
    OutboxActionType type, Func<OutboxAction, CancellationToken, Task<OutboxResult>> run) : IOutboxHandler
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public OutboxActionType Type => type;

    public Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        return run(action, ct);
    }
}
