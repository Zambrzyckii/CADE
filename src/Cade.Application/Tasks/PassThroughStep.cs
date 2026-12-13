using Cade.Application.Delivery;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed class PassThroughStep(TaskState handles, TaskState next, StepNote note) : ITaskStep
{
    public TaskState Handles => handles;

    public Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        attempt.Notes.Add(note);
        return Task.FromResult(TaskStepResult.To(next));
    }
}
