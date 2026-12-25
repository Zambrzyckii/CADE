using Cade.Application.Panel;

namespace Cade.Panel.Api;

internal sealed record AttemptDto(int Number, IReadOnlyList<RunLineDto> Runs, string? Question)
{
    /// <summary>
    /// Unfinished are the runs of the task without a row.
    /// The current attempt is listed before it has a run, except the attempt 0 of a task that was never claimed.
    /// The question of an attempt is its newest, taken with LastOrDefault because the runs of the detail are the oldest first.
    /// </summary>
    public static IReadOnlyList<AttemptDto> ListFor(TaskDetail task, IEnumerable<RunLineDto> unfinished)
    {
        var lines = task.Runs.SelectMany(RunLineDto.LinesOf).Concat(unfinished).ToLookup(line => line.Attempt);
        var numbers = lines.Select(attempt => attempt.Key).OfType<int>();

        if (task.Task.Attempt > 0)
        {
            numbers = numbers.Append(task.Task.Attempt);
        }

        return
        [
            .. numbers.Distinct().OrderDescending().Select(number => new AttemptDto(
                Number: number,
                Runs: [.. lines[number].OrderBy(line => line.StartedAt)],
                Question: task.Runs.LastOrDefault(run => run.Attempt == number && run.Question is not null)?.Question)),
        ];
    }
}
