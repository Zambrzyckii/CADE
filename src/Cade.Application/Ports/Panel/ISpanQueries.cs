using Cade.Application.Panel.Timelines;
using Cade.Application.Telemetry;

namespace Cade.Application.Ports.Panel;

public interface ISpanQueries
{
    // Every span of each trace that holds a span the search picks, by start. Empty when the search picks nothing.
    Task<IReadOnlyList<SpanRecord>> ListTracesAsync(SpanSearch search, CancellationToken ct);
}
