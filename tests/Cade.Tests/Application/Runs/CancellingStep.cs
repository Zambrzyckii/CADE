using Cade.Application.Runs;
using Cade.Application.Runs.Steps;

namespace Cade.Tests.Application.Runs;

internal sealed class CancellingStep(string name, List<string> calls, CancellationTokenSource cancellation) : IRunStep
{
    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        calls.Add(name);
        await cancellation.CancelAsync();
        return StepResult.Continue;
    }
}
