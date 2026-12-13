using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs;

public sealed class RunPreparation(
    ISecretStore secrets, IHarness harness, ICommitAuthorSource authors, ISandboxRuntime runtime, IOptions<SandboxOptions> sandbox)
{
    public async Task<PreparedRun> PrepareAsync(RunRequest request, CancellationToken ct)
    {
        var loaded = secrets.Load();
        var instructions = harness.ReadProjectInstructions(request.Repository);
        var verification = harness.ReadVerification(request.Repository);
        var sidecars = harness.ReadSidecars(request.Repository);
        var template = harness.ReadPromptTemplate();
        var version = harness.ReadVersion();
        var author = authors.Read();
        var image = await runtime.ResolveImageAsync(ImageReference.Parse(sandbox.Value.Image), ct);
        return new PreparedRun(loaded, template, instructions, version, harness.Location, image, author, verification, sidecars);
    }
}
