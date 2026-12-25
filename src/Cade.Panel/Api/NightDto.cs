using Cade.Application.Panel;
using Cade.Domain.Jobs;

namespace Cade.Panel.Api;

internal sealed record NightDto(
    NightLineDto Line, DateTimeOffset WindowStart, DateTimeOffset WindowEnd, string Progress, string? Reason,
    DateTimeOffset? FinishedAt, IReadOnlyList<RunLineDto> Runs, IReadOnlyList<FindingDto> Findings)
{
    /// <summary>
    /// Unfinished holds the runs without a row of every job, live or interrupted.
    /// Only those of this night join its runs.
    /// </summary>
    public static NightDto For(NightRow night, LiveRunDto? run, IReadOnlyList<RunLineDto> unfinished) => new(
        Line: NightLineDto.For(night, run),
        WindowStart: night.WindowStart,
        WindowEnd: night.WindowEnd,
        Progress: JobProgressNames.Name(night.Progress),
        Reason: night.Reason,
        FinishedAt: night.FinishedAt,
        Runs:
        [
            .. night.Runs.SelectMany(RunLineDto.LinesOf)
                .Concat(unfinished.Where(line => line.Job == night.Job.Value))
                .OrderBy(line => line.StartedAt),
        ],
        Findings: [.. night.Findings.Select(finding => FindingDto.For(finding, night.Repository))]);
}
