using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds;

// Claude Code loads CLAUDE.md and .claude/ from its working directory, so a checkout of the agent's commit would let the
// agent write the instructions of its own reviewer. The review therefore gets no workspace and, with no checkout to check,
// no sidecars.
public sealed class ReviewKind(AgentRunner agents, IHarness harness)
    : RunKindDefinition(
        RunKind.Review,
        AgentProfileOptions.ReviewSectionName,
        new RunKindShape(Workspace: false, Sidecars: false, Answer: AnswerKind.Verdict, Skill: SkillNeed.Required),
        [new AnswerStep(agents, RunOutcome.Reviewed, NoVerdict)])
{
    public const string NoVerdict = "the reviewer returned no verdict";

    public override bool Serves(RunRequest request) => request is ReviewRequest;

    public override PromptKind PromptKindFor(RunRequest request) => request switch
    {
        ReviewRequest => PromptKind.Review,
        _ => throw Unserved(request),
    };

    public override IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets) =>
        request switch
        {
            ReviewRequest { Review: var review } => new ReviewPrompt(
                Spec: request.Spec,
                ReviewSkill: harness.ReadSkill(request.Repository, RunKind.Review),
                Rules: rules,
                Diff: review.Diff,
                Handoff: Redacted(secrets, review.Handoff)),
            _ => throw Unserved(request),
        };
}
