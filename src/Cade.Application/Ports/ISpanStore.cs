using Cade.Application.Telemetry;

namespace Cade.Application.Ports;

public interface ISpanStore
{
    // Throws when the batch could not be written. The caller then drops the batch and never sends it again.
    Task StoreAsync(IReadOnlyList<SpanRecord> spans, CancellationToken ct);
}
