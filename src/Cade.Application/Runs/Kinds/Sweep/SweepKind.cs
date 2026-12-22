using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds.Sweep;

// The sweep reads a checkout of the base branch and writes what it finds to findings.jsonl in the handoff folder, which its
// caller reads whatever the outcome. It has no step that commits, scans or pushes, so nothing it changes in the workspace
// leaves the sandbox, and it gets no sidecars because it runs no checks.
// The skill is optional because HarnessPreflight reads a required one before each intake pass, and a project without
// sweep-skill.md still takes issues. A sweep cannot run without it, so the caller asks IHarness.FindSkill first.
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
