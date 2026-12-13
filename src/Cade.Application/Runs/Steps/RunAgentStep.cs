using Cade.Application.Agents;
using Cade.Application.Prompts;
using Cade.Domain.Agents;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class RunAgentStep(AgentRunner agents) : IRunStep
{
    public async Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
    {
        var (run, prepared) = (context.Run, context.Prepared);
        var prompt = prepared.Template.Render(new TaskPrompt(run.Repository, run.Branch, prepared.Instructions, run.Task));

        var agent = await agents.RunAsync(
            new AgentRunRequest(
                run.Id,
                prompt,
                context.Workspace.Location,
                prepared.HarnessLocation,
                prepared.Secrets,
                prepared.Image.Reference,
                prepared.Verification.Project,
                prepared.Sidecars),
            ct);
        run.RecordAgent(agent);

        if (agent.Termination == Termination.TimedOut)
        {
            return StepResult.Finish(RunOutcome.TimedOut);
        }

        return agent.FinishedCleanly ? StepResult.Continue : StepResult.Finish(RunOutcome.AgentFailed);
    }
}
