using Cade.Application.Agents;
using Cade.Application.Prompts;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds;
using Cade.Application.Runs.Steps;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;

namespace Cade.Tests.Support;

// A run kind with the given steps and options name. It serves the requests whose runs record its kind and asks for a
// verdict in a review run, as ImplementKind, FixKind and ReviewKind do, and renders no prompt.
internal sealed class StubRunKind(
    RunKind kind, IReadOnlyList<IRunStep> steps, string optionsName = AgentProfileOptions.AgentSectionName)
    : RunKindDefinition(kind, optionsName, requestsVerdict: kind == RunKind.Review, steps)
{
    public override bool Serves(RunRequest request) => request switch
    {
        ImplementRequest => Kind == RunKind.Implement,
        FixRequest or ContinueRequest => Kind == RunKind.Fix,
        ReviewRequest => Kind == RunKind.Review,
        _ => throw new InvalidOperationException($"Unknown run request {request.GetType().Name}."),
    };

    public override PromptKind PromptKindFor(RunRequest request) =>
        throw new NotSupportedException("A stub run kind renders no prompt.");

    public override IPromptValues PromptValuesFor(RunRequest request, ProjectInstructions instructions, SecretSet secrets) =>
        throw new NotSupportedException("A stub run kind renders no prompt.");
}
