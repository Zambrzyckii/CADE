using Cade.Application.Agents;
using Cade.Application.Ports.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class RunAgentStep(AgentRunner agents, IHandoffStore handoffs) : IRunStep
{
    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var outcome = await agents.RunAsync(context, handoffs.Create(context.Run.Id), ct);
        return outcome is { } finished ? StepResult.Finish(finished) : StepResult.Continue;
    }
}
