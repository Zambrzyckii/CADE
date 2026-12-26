using Cade.Application.Panel;
using Cade.Application.Telemetry;
using Cade.Domain.Jobs;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Timelines;

namespace Cade.Panel.Api.Nights;

internal sealed record NightDto(
    NightLineDto Line, DateTimeOffset WindowStart, DateTimeOffset WindowEnd, string Progress, string? Reason,
    DateTimeOffset? FinishedAt, IReadOnlyList<RunLineDto> Runs, IReadOnlyList<FindingDto> Findings, TimelineDto? Timeline)
{
    public static NightDto For(
        NightRow night, LiveRunDto? run, IReadOnlyList<RunLineDto> unfinished, IReadOnlyList<SpanRecord> spans,
        DateTimeOffset now)
    {
        RunLineDto[] ofJob = [.. unfinished.Where(line => line.Job == night.Job.Value)];
        return new NightDto(
            Line: NightLineDto.For(night, run),
            WindowStart: night.WindowStart,
            WindowEnd: night.WindowEnd,
            Progress: JobProgressNames.Name(night.Progress),
            Reason: night.Reason,
            FinishedAt: night.FinishedAt,
            Runs: [.. night.Runs.SelectMany(RunLines.LinesOf).Concat(ofJob).OrderBy(line => line.StartedAt)],
            Findings: [.. night.Findings.Select(finding => FindingDto.For(finding, night.Repository))],
            Timeline: TimelineOf(night, ofJob, spans, now));
    }

    private static TimelineDto? TimelineOf(
        NightRow night, IReadOnlyList<RunLineDto> unfinished, IReadOnlyList<SpanRecord> spans, DateTimeOffset now)
    {
        var runs = night.Runs.Select(row => row.Id.Value).ToHashSet();
        var ofNight = TimelineBars.OfNight(spans, night.Night, night.Repository.Value, runs);
        return TimelineBars.Of(ofNight, OpenWorkOf(night, unfinished), now);
    }

    private static OpenWork? OpenWorkOf(NightRow night, IReadOnlyList<RunLineDto> unfinished)
    {
        var isWorking = night.Outcome is null && !night.IsWindowOver;
        if (!isWorking)
        {
            return null;
        }

        return new OpenWork(
            Lane: TimelineBars.NightLane,
            Word: TimelineBars.NightWord,
            Since: null,
            LiveRuns: [.. unfinished.Where(line => line.Status == RunLines.LiveStatus)]);
    }
}
