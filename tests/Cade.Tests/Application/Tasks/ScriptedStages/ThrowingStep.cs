using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Tasks.ScriptedStages;

internal sealed class ThrowingStep(TaskState handles, Exception exception) : ITaskStage
{
    public TaskState State => handles;

    public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct) => Task.FromException<StageResult>(exception);
}
