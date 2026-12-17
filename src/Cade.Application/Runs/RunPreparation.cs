using System.Globalization;
using System.Text;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Sandbox;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs;

public sealed class RunPreparation(
    ISecretStore secrets, IHarness harness, ICommitAuthorSource authors, ISandboxRuntime runtime, IOptions<SandboxOptions> sandbox)
{
    public async Task<RunPreparationResult> PrepareAsync(RunRequest request, CancellationToken ct)
    {
        var loaded = secrets.Read();
        var instructions = harness.ReadProjectInstructions(request.Repository);
        var verification = harness.ReadVerification(request.Repository);
        var sidecars = harness.ReadSidecars(request.Repository);
        var prompt = Render(request, instructions, loaded);
        var bytes = Encoding.UTF8.GetByteCount(prompt);
        if (bytes > PromptTemplate.MaxPromptBytes)
        {
            return new RunPreparationResult.OversizedPrompt(string.Create(
                CultureInfo.InvariantCulture,
                $"The rendered {request.Kind.ToString().ToLowerInvariant()} prompt has {bytes} bytes, "
                + $"over the limit of {PromptTemplate.MaxPromptBytes}."));
        }

        var version = harness.ReadVersion();
        var author = authors.Read();
        var image = await runtime.ResolveImageAsync(ImageReference.Parse(sandbox.Value.Image), ct);
        return new RunPreparationResult.Prepared(
            new PreparedRun(loaded, prompt, version, harness.Location, image, author, verification, sidecars));
    }

    private string Render(RunRequest request, ProjectInstructions instructions, SecretSet loaded)
    {
        if (request.Continue is not null && request.Kind != RunKind.Fix)
        {
            throw new InvalidOperationException($"A {request.Kind} run request cannot continue a pull request, only a Fix request can.");
        }

        var template = request.Continue is null ? harness.ReadPromptTemplate(request.Kind) : harness.ReadContinuationTemplate();
        var task = new TaskPrompt(request.Repository, AgentBranch.For(request.Spec.Id), instructions, request.Spec);
        IPromptValues values = request.Kind switch
        {
            RunKind.Implement => task,
            RunKind.Fix => (request.Fix, request.Continue) switch
            {
                ({ } fix, null) => new FixPrompt(task, loaded.Redact(fix.Failure), Redacted(loaded, fix.Handoff)),
                (null, { } continued) => new ContinuePrompt(task, loaded.Redact(continued.Brief)),
                (null, null) => throw MissingInput(request.Kind, nameof(RunRequest.Fix)),
                _ => throw new InvalidOperationException("A Fix run request carries either Fix or Continue, never both."),
            },
            RunKind.Review => request.Review is { } review
                ? new ReviewPrompt(request.Spec, harness.ReadReviewSkill(request.Repository), review.Diff, Redacted(loaded, review.Handoff))
                : throw MissingInput(request.Kind, nameof(RunRequest.Review)),
            _ => throw new ArgumentOutOfRangeException(nameof(request), request.Kind, "Unknown run kind.")
        };

        return template.Render(values);
    }

    // The handoff is written by the agent in a sandbox that holds the Claude token, and the prompt becomes an argv element.
    private static string? Redacted(SecretSet loaded, string? handoff) => handoff is null ? null : loaded.Redact(handoff);

    private static InvalidOperationException MissingInput(RunKind kind, string member) =>
        new($"A {kind} run request needs its {member} input.");
}
