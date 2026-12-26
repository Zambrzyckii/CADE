using System.Runtime.Versioning;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Tests.Application.Tasks.FailingPorts;

namespace Cade.Tests.Application.Tasks.ScriptedStages;

[SupportedOSPlatform("linux")]
internal sealed class UnreadingGateStep(ITaskStage inner, SwitchableSecretStore store) : ITaskStage
{
    public TaskState State => inner.State;

    public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        store.Unreadable = true;
        return inner.RunAsync(attempt, ct);
    }
}
