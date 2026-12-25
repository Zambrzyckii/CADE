using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Tasks.ScriptedStages;

internal sealed class FailingStep(TaskState handles, string message) : ITaskStage
{
    public TaskState State => handles;

    public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct) =>
        Task.FromException<StageResult>(new InvalidOperationException(message));
}
