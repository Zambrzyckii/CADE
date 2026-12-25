using System.Globalization;
using System.Text;
using Cade.Application.Ports;
using Cade.Application.Ports.Runs;
using Cade.Application.Prompts;
using Cade.Application.Runs.Kinds;
using Cade.Application.Sandbox;
using Cade.Application.Verification;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs.Preparation;

public sealed class RunPreparation(
    ISecretStore secrets, IHarness harness, ICommitAuthorSource authors, ISandboxRuntime runtime,
    IOptions<SandboxOptions> sandbox, IEnumerable<RunKindDefinition> kinds)
{
    public async Task<RunPreparationResult> PrepareAsync(RunRequest request, CancellationToken ct)
    {
        var loaded = secrets.Read();
        var instructions = harness.ReadProjectInstructions(request.Repository);
        var verification = harness.ReadVerification(request.Repository);
        var sidecars = harness.ReadSidecars(request.Repository);
        var definition = RunKindDefinition.For(kinds, request);
        var prompt = Render(definition, request, instructions, verification, loaded);
        var bytes = Encoding.UTF8.GetByteCount(prompt);
        if (bytes > PromptTemplate.MaxPromptBytes)
        {
            return new RunPreparationResult.OversizedPrompt(string.Create(
                CultureInfo.InvariantCulture,
                $"The rendered {definition.Kind.ToString().ToLowerInvariant()} prompt has {bytes} bytes, "
                + $"over the limit of {PromptTemplate.MaxPromptBytes}."));
        }

        var version = harness.ReadVersion();
        var author = authors.Read();
        var image = await runtime.ResolveImageAsync(ImageReference.Parse(sandbox.Value.Image), ct);
        return new RunPreparationResult.Prepared(
            new PreparedRun(
                Secrets: loaded,
                Prompt: prompt,
                HarnessVersion: version,
                Harness: harness.Location,
                Image: image,
                Author: author,
                VerificationRules: verification,
                Sidecars: sidecars));
    }

    private string Render(
        RunKindDefinition definition, RunRequest request, ProjectInstructions instructions, VerificationRules rules,
        SecretSet loaded)
    {
        var template = harness.ReadPromptTemplate(definition.PromptKindFor(request));
        var values = definition.PromptValuesFor(request, instructions, rules, loaded);
        return template.Render(values);
    }
}
