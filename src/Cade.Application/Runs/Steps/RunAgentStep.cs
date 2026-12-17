using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs.Steps;

public sealed class RunAgentStep(
    AgentRunner agents, IHandoffStore handoffs, IOptionsMonitor<AgentProfileOptions> profiles) : IRunStep
{
    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var (run, prepared) = (context.Run, context.Prepared);
        var options = profiles.Get(AgentProfileOptions.AgentSectionName);
        var profile = new AgentProfile(
            options.Model, options.MaxTurns, options.MaxBudgetUsd, TimeSpan.FromSeconds(options.TimeoutSeconds), false);
        var agent = await agents.RunAsync(
            new AgentRunRequest(
                run.Id,
                prepared.Prompt,
                context.Workspace.Location,
                prepared.Harness,
                prepared.Secrets,
                prepared.Image.Reference,
                profile,
                prepared.VerificationRules.Project,
                prepared.Sidecars,
                handoffs.Create(run.Id)),
            ct);
        run.RecordTelemetry(agent);

        if (agent.Termination == Termination.TimedOut)
        {
            return StepResult.Finish(RunOutcome.TimedOut);
        }

        return agent.FinishedCleanly ? StepResult.Continue : StepResult.Finish(RunOutcome.AgentFailed);
    }
}
