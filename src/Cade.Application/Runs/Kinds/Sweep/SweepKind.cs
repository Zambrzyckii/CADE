using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds.Sweep;

/// <summary>
/// The sweep reads a checkout of the base branch and writes what it finds to findings.jsonl in the handoff folder.
/// Its caller reads that file whatever the outcome.
/// The skill is optional because HarnessPreflight reads a required one before each intake pass.
/// A project without a sweep skill still takes issues.
/// A sweep cannot run without it, so the caller asks IHarness.FindSkill first.
/// </summary>
public sealed class SweepKind(CreateWorkspaceStep workspace, RunAgentStep agent, FinishSweptStep finish, IHarness harness)
    : RunKindDefinition(
        RunKind.Sweep,
        AgentProfileOptions.SweepSectionName,
        new RunKindShape(Workspace: true, Sidecars: false, Answer: null, Skill: SkillNeed.Optional),
        [workspace, agent, finish])
{
    public override bool Serves(RunRequest request) => request is SweepRequest;

    public override PromptKind PromptKindFor(RunRequest request) => request switch
    {
        SweepRequest => PromptKind.Sweep,
        _ => throw Unserved(request),
    };

    public override IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets) =>
        request switch
        {
            SweepRequest sweep => new SweepPrompt(
                Repository: request.Repository,
                Instructions: instructions,
                SweepSkill: harness.ReadSkill(request.Repository, RunKind.Sweep),
                Night: sweep.Night),
            _ => throw Unserved(request),
        };
}
