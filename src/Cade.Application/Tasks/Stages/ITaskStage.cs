using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Tasks.Stages;

public interface ITaskStage
{
    TaskState State { get; }

    Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct);
}
