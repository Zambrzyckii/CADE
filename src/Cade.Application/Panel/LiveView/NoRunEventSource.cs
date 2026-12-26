using System.Runtime.CompilerServices;
using Cade.Application.Ports.Panel;
using Cade.Application.Runs.Events;

namespace Cade.Application.Panel.LiveView;

public sealed class NoRunEventSource : IRunEventSource
{
    public bool IsReachable => false;

    public bool IsConfigured => false;

    public async IAsyncEnumerable<RunEvent> ReadAllAsync([EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        yield break;
    }
}
