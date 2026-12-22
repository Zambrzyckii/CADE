using Cade.Application.Agents;
using Cade.Application.Prompts;
using Cade.Application.Runs.Steps;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs.Kinds;

// What a run kind declares about itself. RunPreparation, RunService, RunPipeline and ProvenanceFactory resolve the definition
// that serves a request instead of switching on the request. Kind is the RunKind the run records, Steps run in order until
// one finishes the run, and OptionsName names the AgentProfileOptions that ProfileFrom turns into the AgentProfile of the run.
// RunService reads those options once per run and puts the profile and the Shape on the RunContext.
public abstract class RunKindDefinition(RunKind kind, string optionsName, RunKindShape shape, IReadOnlyList<IRunStep> steps)
{
    public static RunKindDefinition For(IEnumerable<RunKindDefinition> definitions, RunRequest request) =>
        definitions.FirstOrDefault(definition => definition.Serves(request))
        ?? throw new InvalidOperationException($"No run kind definition is registered for {request.GetType().Name}.");

    public abstract bool Serves(RunRequest request);

    // The template of the request. RunPreparation reads it before PromptValuesFor gives the values it renders.
    public abstract PromptKind PromptKindFor(RunRequest request);

    public abstract IPromptValues PromptValuesFor(
        RunRequest request, ProjectInstructions instructions, VerificationRules rules, SecretSet secrets);

    public RunKind Kind { get; } = kind;

    public IReadOnlyList<IRunStep> Steps { get; } = steps;

    public string OptionsName { get; } = optionsName;

    public RunKindShape Shape { get; } = shape;

    public AgentProfile ProfileFrom(AgentProfileOptions options) =>
        new(
            options.Model, options.Effort, options.MaxTurns, options.MaxBudgetUsd,
            TimeSpan.FromSeconds(options.TimeoutSeconds), Shape.Answer);

    protected static TaskPrompt TaskPromptFor(RunRequest request, ProjectInstructions instructions, VerificationRules rules) =>
        new(request.Repository, AgentBranch.For(request.Spec.Id), instructions, rules, request.Spec);

    // The handoff is written by the agent in a sandbox that holds the Claude token, and the prompt becomes an argv element.
    protected static string? Redacted(SecretSet secrets, string? handoff) => handoff is null ? null : secrets.Redact(handoff);

    protected InvalidOperationException Unserved(RunRequest request) =>
        new($"The {Kind} run kind does not serve {request.GetType().Name}.");
}
