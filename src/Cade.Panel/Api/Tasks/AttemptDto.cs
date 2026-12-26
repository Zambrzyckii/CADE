using Cade.Application.Panel;
using Cade.Application.Telemetry;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Timelines;

namespace Cade.Panel.Api.Tasks;

internal sealed record AttemptDto(int Number, IReadOnlyList<RunLineDto> Runs, string? Question, TimelineDto? Timeline)
{
    public static IReadOnlyList<AttemptDto> ListFor(
        TaskDetail task, IEnumerable<RunLineDto> unfinished, IReadOnlyList<SpanRecord> spans, DateTimeOffset now)
    {
        var lines = task.Runs.SelectMany(RunLines.LinesOf).Concat(unfinished).ToLookup(line => line.Attempt);
        var numbers = lines.Select(attempt => attempt.Key).OfType<int>();

        if (task.Task.Attempt > 0)
        {
            numbers = numbers.Append(task.Task.Attempt);
        }

        return
        [
            .. numbers.Distinct().OrderDescending().Select(number => For(
                number, task, [.. lines[number].OrderBy(line => line.StartedAt)], spans, now)),
        ];
    }

    private static AttemptDto For(
        int number, TaskDetail task, IReadOnlyList<RunLineDto> lines, IReadOnlyList<SpanRecord> spans, DateTimeOffset now)
    {
        var runs = task.Runs.Where(run => run.Attempt == number).Select(run => run.Id.Value).ToHashSet();
        var ofAttempt = TimelineBars.OfAttempt(spans, number, runs);
        return new AttemptDto(
            Number: number,
            Runs: lines,
            Question: task.Runs.LastOrDefault(run => run.Attempt == number && run.Question is not null)?.Question,
            Timeline: TimelineBars.Of(ofAttempt, OpenWorkOf(task.Task, number, lines), now));
    }

    private static OpenWork? OpenWorkOf(TaskRow task, int attempt, IReadOnlyList<RunLineDto> lines)
    {
        var isWorking = attempt == task.Attempt && task.State.IsLeased && task.HasLiveLease;
        if (!isWorking)
        {
            return null;
        }

        return new OpenWork(
            Lane: TimelineBars.StageLane,
            Word: TaskStateNames.Name(task.State),
            Since: task.StateSince,
            LiveRuns: [.. lines.Where(line => line.Status == RunLines.LiveStatus)]);
    }
}
