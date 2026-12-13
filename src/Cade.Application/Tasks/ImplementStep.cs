using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed class ImplementStep(RunService runs) : ITaskStep
{
    public TaskState Handles => TaskState.Running;

    public async Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var task = attempt.Task;
        attempt.Implement = await runs.RunAsync(
            new RunRequest(RunKind.Implement, task.Spec, task.Repository, task.BaseBranch), ct);
        return ImplementOutcomes.For(attempt.Implement);
    }
}
