using Cade.Panel.Api.Tasks;

namespace Cade.Panel.Api.Runs;

internal sealed record RunLineDto(
    string Id, string Role, string? Kind, TaskRefDto? Task, long? Job, int? Attempt, string? Model, DateTimeOffset StartedAt,
    long? DurationMs, decimal? CostUsd, int? Turns, int? ToolCalls, string Status, string? Outcome, string? Verdict,
    bool WentWrong, string? Reason, bool Asked, bool ProposedSplit);
