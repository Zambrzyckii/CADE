using Cade.Application.Agents;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds.Triage;

/// <summary>
/// The triage reads a checkout of the base branch and answers once with a verdict for each finding it was given.
/// Its answer is an UncheckedTriage, which its caller checks and redacts with TriageAnswers.For.
/// </summary>
public sealed class TriageKind(CreateWorkspaceStep workspace, AgentRunner agents)
    : RunKindDefinition(
        RunKind.Triage,
        AgentProfileOptions.TriageSectionName,
        new RunKindShape(Workspace: true, Sidecars: false, Answer: AnswerKind.Triage, Skill: SkillNeed.None),
        [workspace, new AnswerStep(agents, RunOutcome.Triaged, NoTriage)])
{
    public const string NoTriage = "the triage returned no answer";

    public override bool Serves(RunRequest request) => request is TriageRequest;

    public override PromptKind PromptKindFor(RunRequest request) => request switch
    {
        TriageRequest => PromptKind.Triage,
        _ => throw Unserved(request),
    };

    public override IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets) =>
        request switch
        {
            TriageRequest triage => new TriagePrompt(
                Repository: request.Repository,
                Instructions: instructions,
                Rules: rules,
                Night: triage.Night,
                Triage: triage.Triage),
            _ => throw Unserved(request),
        };
}
