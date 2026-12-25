using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Tasks.ScriptedStages;

/// <summary>
/// Builds its result while it runs, so an exception of that build reaches the pipeline like one of a real stage.
/// </summary>
internal sealed class BuildingStep(TaskState handles, Func<StageResult> build) : ITaskStage
{
    public TaskState State => handles;

    public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct) => Task.FromResult(build());
}
