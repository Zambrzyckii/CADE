using Cade.Application.Agents;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class AnswerStep(AgentRunner agents, RunOutcome answered, string noAnswer) : IRunStep
{
    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var outcome = await agents.RunAsync(context, handoff: null, ct);
        if (outcome is { } finished)
        {
            return StepResult.Finish(finished);
        }

        return context.Telemetry.Answer is null
            ? StepResult.Finish(RunOutcome.AgentFailed, noAnswer)
            : StepResult.Finish(answered);
    }
}
