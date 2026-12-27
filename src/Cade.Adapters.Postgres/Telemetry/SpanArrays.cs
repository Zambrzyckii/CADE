using Cade.Application.Telemetry;

namespace Cade.Adapters.Postgres.Telemetry;

internal static class SpanArrays
{
    public static object Of(IReadOnlyList<SpanRecord> spans) => new
    {
        traceIds = spans.Select(span => span.TraceId).ToArray(),
        spanIds = spans.Select(span => span.SpanId).ToArray(),
        parentIds = spans.Select(span => span.ParentSpanId).ToArray(),
        names = spans.Select(span => span.Name).ToArray(),
        startedAt = spans.Select(span => span.StartedAt.ToUniversalTime()).ToArray(),
        durations = spans.Select(span => (long)span.Duration.TotalMilliseconds).ToArray(),
        failed = spans.Select(span => span.Failed).ToArray(),
        attributes = spans.Select(SpanJson.Attributes).ToArray(),
        events = spans.Select(SpanJson.Events).ToArray(),
    };
}
