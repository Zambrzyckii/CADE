using System.Text.Json;

namespace Cade.Adapters.ClaudeCode.StreamJson;

internal sealed record ResultDto(
    string? SessionId,
    string? Subtype,
    bool? IsError,
    int? NumTurns,
    decimal? TotalCostUsd,
    long? DurationMs,
    string? StopReason,
    JsonElement? StructuredOutput);
