using Cade.Application.Panel;

namespace Cade.Panel.Api;

internal sealed record AttemptDto(int Number, IReadOnlyList<RunLineDto> Runs, string? Question)
{
    // The newest attempt first. Unfinished are the runs of the task without a row.
    public static IReadOnlyList<AttemptDto> ListFor(TaskDetail task, IEnumerable<RunLineDto> unfinished)
    {
        var lines = task.Runs.SelectMany(RunLineDto.LinesOf).Concat(unfinished).ToLookup(line => line.Attempt);
        var numbers = lines.Select(attempt => attempt.Key).OfType<int>();

        // The current attempt has its box before its first run. A task that was never claimed is in the attempt 0.
        if (task.Task.Attempt > 0)
        {
            numbers = numbers.Append(task.Task.Attempt);
        }

        return
        [
            .. numbers.Distinct().OrderDescending().Select(number => new AttemptDto(
                Number: number,
                Runs: [.. lines[number].OrderBy(line => line.StartedAt)],
                // The runs of the detail are the oldest first, so the last one with a question is the newest.
                Question: task.Runs.LastOrDefault(run => run.Attempt == number && run.Question is not null)?.Question)),
        ];
    }
}
