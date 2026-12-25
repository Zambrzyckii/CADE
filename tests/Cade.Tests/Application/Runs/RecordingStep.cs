using Cade.Application.Runs;
using Cade.Application.Runs.Steps;

namespace Cade.Tests.Application.Runs;

internal sealed class RecordingStep(string name, List<string> calls, StepResult result) : IRunStep
{
    public Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        calls.Add(name);
        return Task.FromResult(result);
    }
}
