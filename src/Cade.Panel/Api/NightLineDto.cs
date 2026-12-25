using Cade.Application.Panel;
using Cade.Domain.Jobs;

namespace Cade.Panel.Api;

internal sealed record NightLineDto(
    long Job, string Repository, DateOnly Night, string? Outcome, int RunsStarted, decimal? CostUsd, int Findings,
    bool Interrupted, LiveRunDto? Run)
{
    /// <summary>
    /// <see cref="CostUsd"/> is null while the night has no outcome.
    /// A run gets its row only when it ends, so the sum of an open night would leave out the run that still works.
    /// </summary>
    public static NightLineDto For(NightRow night, LiveRunDto? run) => new(
        Job: night.Job.Value,
        Repository: night.Repository.Value,
        Night: night.Night,
        Outcome: night.Outcome is { } outcome ? JobOutcomeNames.Name(outcome) : null,
        RunsStarted: night.RunsStarted,
        CostUsd: night.Outcome is null ? null : night.CostUsd,
        Findings: night.Findings.Count,
        Interrupted: night.Outcome is null && night.IsWindowOver,
        Run: run);
}
