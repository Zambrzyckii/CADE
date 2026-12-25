namespace Cade.Adapters.Kafka;

internal sealed record RunEventDto(int V, string? Type, string? Run, int? Seq, string? At)
{
    public string? Kind { get; init; }
    public string? Model { get; init; }
    public string? Task { get; init; }
    public int? Attempt { get; init; }
    public long? Job { get; init; }
    public string? Text { get; init; }
    public string? Call { get; init; }
    public string? Tool { get; init; }
    public string? Detail { get; init; }
    public bool? Failed { get; init; }
    public string? Outcome { get; init; }
    public long? DurationMs { get; init; }
    public int? Turns { get; init; }
    public decimal? CostUsd { get; init; }
}
