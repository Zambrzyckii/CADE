using Cade.Application.Agents;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs.Steps;

public sealed class RunReviewerStep(AgentRunner agents, IOptionsMonitor<AgentProfileOptions> profiles) : IRunStep
{
    public const string NoVerdict = "the reviewer returned no verdict";

    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var (run, prepared) = (context.Run, context.Prepared);
        var options = profiles.Get(AgentProfileOptions.ReviewSectionName);
        var profile = new AgentProfile(
            options.Model, options.MaxTurns, options.MaxBudgetUsd, TimeSpan.FromSeconds(options.TimeoutSeconds), true);
        var agent = await agents.RunAsync(
            new AgentRunRequest(
                run.Id,
                prepared.Prompt,
                null,
                prepared.Harness,
                prepared.Secrets,
                prepared.Image.Reference,
                profile,
                prepared.VerificationRules.Project,
                [],
                null),
            ct);
        run.RecordTelemetry(agent);

        if (agent.Termination == Termination.TimedOut)
        {
            return StepResult.Finish(RunOutcome.TimedOut);
        }

        if (!agent.FinishedCleanly)
        {
            return StepResult.Finish(RunOutcome.AgentFailed);
        }

        return agent.Verdict is null ? StepResult.Finish(RunOutcome.AgentFailed, NoVerdict) : StepResult.Finish(RunOutcome.Reviewed);
    }
}
