using Cade.Application.Panel;
using Cade.Domain.Jobs;

namespace Cade.Panel.Api;

internal sealed record NightLineDto(
    long Job, string Repository, DateOnly Night, string? Outcome, int RunsStarted, decimal? CostUsd, int Findings,
    bool Interrupted, LiveRunDto? Run)
{
    public static NightLineDto For(NightRow night, LiveRunDto? run) => new(
        Job: night.Job.Value,
        Repository: night.Repository.Value,
        Night: night.Night,
        Outcome: night.Outcome is { } outcome ? JobOutcomeNames.Name(outcome) : null,
        RunsStarted: night.RunsStarted,
        // The row of an open job holds the reserved budget and not what was spent.
        CostUsd: night.Outcome is null ? null : night.CostUsd,
        Findings: night.Findings.Count,
        Interrupted: night.Outcome is null && night.IsWindowOver,
        Run: run);
}
