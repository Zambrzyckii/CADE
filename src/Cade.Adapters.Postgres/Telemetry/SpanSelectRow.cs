namespace Cade.Adapters.Postgres.Telemetry;

internal sealed class SpanSelectRow
{
    public string TraceId { get; set; } = "";

    public string SpanId { get; set; } = "";

    public string? ParentSpanId { get; set; }

    public string Name { get; set; } = "";

    public DateTime StartedAt { get; set; }

    public long DurationMs { get; set; }

    public bool Failed { get; set; }

    public string Attributes { get; set; } = "";

    public string Events { get; set; } = "";
}
