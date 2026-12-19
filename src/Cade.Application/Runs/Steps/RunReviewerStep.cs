using Cade.Application.Agents;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class RunReviewerStep(AgentRunner agents) : IRunStep
{
    public const string NoVerdict = "the reviewer returned no verdict";

    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var outcome = await agents.RunAsync(context, handoff: null, ct);
        if (outcome is { } finished)
        {
            return StepResult.Finish(finished);
        }

        return context.Telemetry.Verdict is null
            ? StepResult.Finish(RunOutcome.AgentFailed, NoVerdict)
            : StepResult.Finish(RunOutcome.Reviewed);
    }
}
