using Cade.Application.Agents;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

// The one step of a kind whose agent returns a structured answer. The kind builds it with its own outcome for a run that
// answered and its own error for a clean session without an answer.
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
