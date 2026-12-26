using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Tasks.ScriptedStages;

internal sealed class StoppingStep(TaskState handles, CancellationTokenSource stop) : ITaskStage
{
    public TaskState State => handles;

    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        await stop.CancelAsync();
        throw new OperationCanceledException(stop.Token);
    }
}
