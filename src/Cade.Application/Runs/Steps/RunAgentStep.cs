using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs.Steps;

public sealed class RunAgentStep(AgentRunner agents, IHandoffStore handoffs, IOptions<AgentOptions> options) : IRunStep
{
    public async Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
    {
        var (run, prepared) = (context.Run, context.Prepared);
        var agent = await agents.RunAsync(
            new AgentRunRequest(
                run.Id,
                prepared.Prompt,
                context.Workspace.Location,
                prepared.HarnessLocation,
                prepared.Secrets,
                prepared.Image.Reference,
                options.Value.ToProfile(),
                prepared.Verification.Project,
                prepared.Sidecars,
                handoffs.Create(run.Id)),
            ct);
        run.RecordAgent(agent);

        if (agent.Termination == Termination.TimedOut)
        {
            return StepResult.Finish(RunOutcome.TimedOut);
        }

        return agent.FinishedCleanly ? StepResult.Continue : StepResult.Finish(RunOutcome.AgentFailed);
    }
}
