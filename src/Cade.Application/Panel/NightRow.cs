using Cade.Domain.Jobs;
using Cade.Domain.Repositories;

namespace Cade.Application.Panel;

/// <summary>Runs and Findings are those of the job, the oldest first.</summary>
public sealed record NightRow(
    JobKey Job, RepositoryId Repository, DateOnly Night, DateTimeOffset WindowStart, DateTimeOffset WindowEnd,
    JobOutcome? Outcome, JobProgress Progress, string? Reason, int RunsStarted, decimal CostUsd, DateTimeOffset? FinishedAt,
    bool IsWindowOver, IReadOnlyList<RunRow> Runs, IReadOnlyList<NightFinding> Findings);
