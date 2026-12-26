namespace Cade.Adapters.Postgres.Panel.Statistics;

internal sealed class StageFactSelectRow
{
    public string TraceId { get; set; } = "";

    public string SpanId { get; set; } = "";

    public string Name { get; set; } = "";

    public DateTime StartedAt { get; set; }

    public long DurationMs { get; set; }
}
