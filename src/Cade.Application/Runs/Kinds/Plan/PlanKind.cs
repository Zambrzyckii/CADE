using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds.Plan;

// The planner reads a checkout of the base branch and answers once with the split of an epic. It has no step that commits,
// scans or pushes, so nothing it changes in the workspace leaves the sandbox, and it gets no sidecars because it runs no
// checks.
public sealed class PlanKind(CreateWorkspaceStep workspace, AgentRunner agents, IHarness harness)
    : RunKindDefinition(
        RunKind.Plan,
        AgentProfileOptions.PlanSectionName,
        new RunKindShape(Workspace: true, Sidecars: false, Answer: AnswerKind.Split, Skill: SkillNeed.Required),
        [workspace, new AnswerStep(agents, RunOutcome.Planned, NoSplit)])
{
    public const string NoSplit = "the planner returned no split";

    public override bool Serves(RunRequest request) => request is PlanRequest;

    public override PromptKind PromptKindFor(RunRequest request) => request switch
    {
        PlanRequest => PromptKind.Plan,
        _ => throw Unserved(request),
    };

    public override IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets) =>
        request switch
        {
            PlanRequest { Plan: var plan } => new PlanPrompt(
                Repository: request.Repository,
                Instructions: instructions,
                PlanSkill: harness.ReadSkill(request.Repository, RunKind.Plan),
                Rules: rules,
                Spec: request.Spec,
                Feedback: plan.Feedback is { } feedback ? secrets.Redact(feedback) : null),
            _ => throw Unserved(request),
        };
}
