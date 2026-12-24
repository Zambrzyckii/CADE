using Cade.Application.Panel;
using Cade.Domain.Tasks;

namespace Cade.Panel.Api;

internal sealed record ActiveTaskDto(
    TaskRefDto Task, string State, int Step, int Attempt, DateTimeOffset StateSince, bool Interrupted, LiveRunDto? Run)
{
    public static ActiveTaskDto For(ActiveTaskRow task, LiveRunDto? run) => new(
        Task: TaskRefDto.For(task),
        State: task.State.Name,
        Step: TaskLineDto.StepOf(task.State),
        Attempt: task.Attempt,
        StateSince: task.StateSince,
        Interrupted: task.State.IsLeased && !task.HasLiveLease,
        Run: run);
}
