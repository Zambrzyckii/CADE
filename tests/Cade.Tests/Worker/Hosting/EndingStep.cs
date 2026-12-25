using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Worker.Hosting;

internal sealed class EndingStep : ITaskStage
{
    public TaskState State => TaskState.Running;

    public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct) =>
        Task.FromResult<StageResult>(new StageResult.Transition(TaskState.NeedsHuman, "scope test"));
}
