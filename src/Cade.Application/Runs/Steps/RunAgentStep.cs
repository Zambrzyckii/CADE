using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class RunAgentStep(AgentRunner agents, IHandoffStore handoffs) : IRunStep
{
    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var (run, prepared) = (context.Run, context.Prepared);
        var agent = await agents.RunAsync(
            new AgentRunRequest(
                Run: run.Id,
                Prompt: prepared.Prompt,
                Workspace: context.Workspace.Location,
                Harness: prepared.Harness,
                Secrets: prepared.Secrets,
                Image: prepared.Image.Reference,
                Profile: context.Profile,
                Project: ProjectName.Parse(prepared.VerificationRules.Project),
                Sidecars: prepared.Sidecars,
                Handoff: handoffs.Create(run.Id)),
            ct);
        run.RecordTelemetry(agent);

        if (agent.Termination == Termination.TimedOut)
        {
            return StepResult.Finish(RunOutcome.TimedOut);
        }

        return agent.FinishedCleanly ? StepResult.Continue : StepResult.Finish(RunOutcome.AgentFailed);
    }
}
