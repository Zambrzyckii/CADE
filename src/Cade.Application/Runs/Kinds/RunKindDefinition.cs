using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds;

/// <summary>
/// Steps run in order until one finishes the run.
/// A kind that has no step that commits, scans or pushes lets nothing it changes in the workspace leave the sandbox.
/// Such a kind gets no sidecars, because it runs no checks.
/// </summary>
public abstract class RunKindDefinition(RunKind kind, string optionsName, RunKindShape shape, IReadOnlyList<IRunStep> steps)
{
    public static RunKindDefinition For(IEnumerable<RunKindDefinition> definitions, RunRequest request) =>
        definitions.FirstOrDefault(definition => definition.Serves(request))
        ?? throw new InvalidOperationException($"No run kind definition is registered for {request.GetType().Name}.");

    public abstract bool Serves(RunRequest request);

    public abstract PromptKind PromptKindFor(RunRequest request);

    public abstract IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets);

    public RunKind Kind { get; } = kind;

    public AgentRole Role => AgentRoles.Of(Kind);

    public IReadOnlyList<IRunStep> Steps { get; } = steps;

    public string OptionsName { get; } = optionsName;

    public RunKindShape Shape { get; } = shape;

    public AgentProfile ProfileFrom(RoleValues values) =>
        new(
            Model: values.Model,
            Effort: values.Effort,
            MaxTurns: values.MaxTurns,
            MaxBudgetUsd: values.MaxBudgetUsd,
            Timeout: TimeSpan.FromSeconds(values.TimeoutSeconds),
            Answer: Shape.Answer);

    protected static TaskPrompt TaskPromptFor(RunRequest request, ProjectInstructions instructions, VerificationRules rules) =>
        new(request.Repository, AgentBranch.For(request.Spec.Id), instructions, rules, request.Spec);

    // The agent writes the handoff in a sandbox that holds the Claude token, and the prompt becomes an argv element.
    protected static string? Redacted(SecretSet secrets, string? handoff) => handoff is null ? null : secrets.Redact(handoff);

    protected InvalidOperationException Unserved(RunRequest request) =>
        new($"The {Kind} run kind does not serve {request.GetType().Name}.");
}
