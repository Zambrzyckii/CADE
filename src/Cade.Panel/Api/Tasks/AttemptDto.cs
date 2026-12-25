using Cade.Application.Panel;
using Cade.Panel.Api.Runs;

namespace Cade.Panel.Api.Tasks;

internal sealed record AttemptDto(int Number, IReadOnlyList<RunLineDto> Runs, string? Question)
{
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
