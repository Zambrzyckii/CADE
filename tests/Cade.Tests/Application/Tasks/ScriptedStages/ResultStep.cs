using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Tasks.ScriptedStages;

internal sealed class ResultStep(TaskState handles, StageResult result, CancellationTokenSource? stop = null) : ITaskStage
{
    public TaskState State => handles;

    public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        stop?.Cancel();
        return Task.FromResult(result);
    }
}
