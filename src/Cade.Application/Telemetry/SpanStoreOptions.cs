namespace Cade.Application.Telemetry;

public sealed class SpanStoreOptions
{
    public const string SectionName = "Cade:Spans";

    // 0 keeps no span.
    public int RetentionDays { get; set; }
}
