using Cade.Application.Agents;
using Cade.Application.Prompts;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds;
using Cade.Application.Runs.Kinds.Plan;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Tests.Support;

// A run kind with the given steps and options name. It serves the requests whose runs record its kind and has the shape
// of that kind, as ImplementKind, FixKind, ReviewKind and PlanKind do, and renders no prompt.
internal sealed class StubRunKind(
    RunKind kind, IReadOnlyList<IRunStep> steps, string optionsName = AgentProfileOptions.AgentSectionName)
    : RunKindDefinition(kind, optionsName, ShapeOf(kind), steps)
{
    // A review has the shape of ReviewKind, a plan the shape of PlanKind, and every other kind the shape of ImplementKind.
    public static RunKindShape ShapeOf(RunKind kind) => kind switch
    {
        RunKind.Review =>
            new RunKindShape(Workspace: false, Sidecars: false, Answer: AnswerKind.Verdict, Skill: SkillNeed.Required),
        RunKind.Plan => new RunKindShape(Workspace: true, Sidecars: false, Answer: AnswerKind.Split, Skill: SkillNeed.Required),
        _ => new RunKindShape(Workspace: true, Sidecars: true, Answer: null, Skill: SkillNeed.None),
    };

    public override bool Serves(RunRequest request) => request switch
    {
        ImplementRequest => Kind == RunKind.Implement,
        FixRequest or ContinueRequest => Kind == RunKind.Fix,
        ReviewRequest => Kind == RunKind.Review,
        PlanRequest => Kind == RunKind.Plan,
        _ => throw new InvalidOperationException($"Unknown run request {request.GetType().Name}."),
    };

    public override PromptKind PromptKindFor(RunRequest request) =>
        throw new NotSupportedException("A stub run kind renders no prompt.");

    public override IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets) =>
        throw new NotSupportedException("A stub run kind renders no prompt.");
}
