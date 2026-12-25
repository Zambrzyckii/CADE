using System.Runtime.CompilerServices;
using Cade.Application.Ports;
using Cade.Application.Runs.Events;

namespace Cade.Application.Panel;

/// <summary>The default of the port, for a panel that no servers are named for.</summary>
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
