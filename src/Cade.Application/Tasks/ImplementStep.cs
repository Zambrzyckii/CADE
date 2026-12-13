using Cade.Application.Runs;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed class ImplementStep(RunService runs) : ITaskStep
{
    public TaskState Handles => TaskState.Running;

    public async Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var task = attempt.Task;
        try
        {
            attempt.Implement = await runs.RunAsync(new RunRequest(RunKind.Implement, task.Spec, task.Repository, task.BaseBranch), ct);
        }
        catch (InvalidInputException exception)
        {
            return TaskStepResult.Retry(
                $"orchestrator error before the agent: {exception.Message}", ImplementOutcomes.ErrorRetryDelay);
        }

        return ImplementOutcomes.For(attempt.Implement);
    }
}
