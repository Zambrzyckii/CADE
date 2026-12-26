using System.Collections.Concurrent;
using Cade.Application.Ports;
using Cade.Application.Telemetry;

namespace Cade.Tests.Support.Telemetry;

// Keeps every batch it was given, safe for several threads, and then does what the test passed in.
internal sealed class ScriptedSpanStore(Func<IReadOnlyList<SpanRecord>, CancellationToken, Task> act) : ISpanStore
{
    private readonly ConcurrentQueue<IReadOnlyList<SpanRecord>> _batches = new();

    public IReadOnlyCollection<IReadOnlyList<SpanRecord>> Batches => _batches;

    public Task StoreAsync(IReadOnlyList<SpanRecord> spans, CancellationToken ct)
    {
        _batches.Enqueue(spans);
        return act(spans, ct);
    }
}
