using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds;

public sealed class ReviewKind(RunReviewerStep reviewer, IHarness harness)
    : RunKindDefinition(RunKind.Review, AgentProfileOptions.ReviewSectionName, requestsVerdict: true, [reviewer])
{
    public override bool Serves(RunRequest request) => request is ReviewRequest;

    public override PromptKind PromptKindFor(RunRequest request) => request switch
    {
        ReviewRequest => PromptKind.Review,
        _ => throw Unserved(request),
    };

    public override IPromptValues PromptValuesFor(RunRequest request, ProjectInstructions instructions, SecretSet secrets) =>
        request switch
        {
            ReviewRequest { Review: var review } => new ReviewPrompt(
                Spec: request.Spec,
                ReviewSkill: harness.ReadReviewSkill(request.Repository),
                Diff: review.Diff,
                Handoff: Redacted(secrets, review.Handoff)),
            _ => throw Unserved(request),
        };
}
