namespace Cade.Application.Telemetry;

/// <summary>
/// A finished span as the core keeps it. Texts holds the attributes whose value is a word or an id,
/// and Numbers those whose value is a number. Neither holds free text, because Spans sets no such attribute.
/// </summary>
public sealed record SpanRecord(
    string TraceId, string SpanId, string? ParentSpanId, string Name, DateTimeOffset StartedAt, TimeSpan Duration,
    bool Failed, IReadOnlyDictionary<string, string> Texts, IReadOnlyDictionary<string, double> Numbers,
    IReadOnlyList<SpanMark> Marks);
