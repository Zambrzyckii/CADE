using Cade.Application.Agents;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds.Implement;

public sealed class ImplementKind(
    CreateWorkspaceStep workspace, RunAgentStep agent, KeepDocumentStep document, CommitChangesStep commit, ScanCommitStep scan,
    FinishCommittedStep finish)
    : RunKindDefinition(
        RunKind.Implement,
        AgentProfileOptions.AgentSectionName,
        new RunKindShape(Workspace: true, Sidecars: true, Answer: null, Skill: SkillNeed.None),
        [workspace, agent, document, commit, scan, finish])
{
    public override bool Serves(RunRequest request) => request is ImplementRequest;

    public override PromptKind PromptKindFor(RunRequest request) => request switch
    {
        ImplementRequest => PromptKind.Implement,
        _ => throw Unserved(request),
    };

    public override IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets) =>
        request switch
        {
            ImplementRequest => TaskPromptFor(request, instructions, rules),
            _ => throw Unserved(request),
        };
}
