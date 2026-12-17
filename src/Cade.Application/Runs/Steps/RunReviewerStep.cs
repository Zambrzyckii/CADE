using Cade.Application.Agents;
using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class RunReviewerStep(AgentRunner agents) : IRunStep
{
    public const string NoVerdict = "the reviewer returned no verdict";

    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var (run, prepared) = (context.Run, context.Prepared);
        var agent = await agents.RunAsync(
            new AgentRunRequest(
                Run: run.Id,
                Prompt: prepared.Prompt,
                Workspace: null,
                Harness: prepared.Harness,
                Secrets: prepared.Secrets,
                Image: prepared.Image.Reference,
                Profile: context.Profile,
                Project: ProjectName.Parse(prepared.VerificationRules.Project),
                Sidecars: [],
                Handoff: null),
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
