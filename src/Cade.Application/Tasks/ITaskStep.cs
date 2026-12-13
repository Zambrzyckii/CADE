using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public interface ITaskStep
{
    TaskState Handles { get; }

    Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct);
}
