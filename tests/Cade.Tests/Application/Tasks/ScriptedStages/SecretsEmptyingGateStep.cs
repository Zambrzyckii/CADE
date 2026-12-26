using System.Runtime.Versioning;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Tasks.ScriptedStages;

[SupportedOSPlatform("linux")]
internal sealed class SecretsEmptyingGateStep(ITaskStage inner, RunScenario scenario) : ITaskStage
{
    public TaskState State => inner.State;

    public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        scenario.WithSecrets("");
        return inner.RunAsync(attempt, ct);
    }
}
