using Cade.Application.Panel;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Tasks;

namespace Cade.Panel.Api.Now;

internal sealed record ActiveTaskDto(
    TaskRefDto Task, string Kind, string State, int Step, int Attempt, DateTimeOffset StateSince, bool Interrupted,
    LiveRunDto? Run)
{
    public static ActiveTaskDto For(ActiveTaskRow task, LiveRunDto? run) => new(
        Task: TaskRefDto.For(task),
        Kind: TaskKindNames.Name(task.Kind),
        State: task.State.Name,
        Step: LineSteps.StepOf(task.State),
        Attempt: task.Attempt,
        StateSince: task.StateSince,
        Interrupted: task.State.IsLeased && !task.HasLiveLease,
        Run: run);
}
