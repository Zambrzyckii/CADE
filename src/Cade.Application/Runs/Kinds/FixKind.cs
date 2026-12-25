using Cade.Application.Agents;
using Cade.Application.Prompts;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds;

/// <summary>
/// Serves both the fix of an attempt and the continuation of an open pull request.
/// Both record RunKind.Fix and make their commit with the steps of an implement run.
/// </summary>
public sealed class FixKind(ImplementKind implement)
    : RunKindDefinition(
        RunKind.Fix,
        AgentProfileOptions.AgentSectionName,
        new RunKindShape(Workspace: true, Sidecars: true, Answer: null, Skill: SkillNeed.None),
        implement.Steps)
{
    public override bool Serves(RunRequest request) => request is FixRequest or ContinueRequest;

    public override PromptKind PromptKindFor(RunRequest request) => request switch
    {
        FixRequest => PromptKind.Fix,
        ContinueRequest => PromptKind.Continue,
        _ => throw Unserved(request),
    };

    public override IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets) =>
        request switch
        {
            FixRequest { Fix: var fix } => new FixPrompt(
                Prompt: TaskPromptFor(request, instructions, rules),
                Failure: secrets.Redact(fix.Failure),
                Handoff: Redacted(secrets, fix.Handoff)),
            ContinueRequest { Continue: var continued } =>
                new ContinuePrompt(TaskPromptFor(request, instructions, rules), secrets.Redact(continued.Brief)),
            _ => throw Unserved(request),
        };
}
