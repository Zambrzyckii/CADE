using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using Cade.Application.Ports;
using Cade.Domain.Secrets;

namespace Cade.Tests.Application.Tasks.FailingPorts;

[SupportedOSPlatform("linux")]
internal sealed class UnreadableAfterVerifierSecretStore(ScriptedSandboxRuntime sandbox) : ISecretStore
{
    public SecretSet Read() => sandbox.VerifierSpecs.Count > 0
        ? throw new IOException("secrets file is gone")
        : new SecretSet(
            [
                new Secret(SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN"), RunScenario.ClaudeToken),
                new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), RunScenario.GitHubToken)
            ]);

    public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
    {
        try
        {
            loaded = Read();
            failure = null;
            return true;
        }
        catch (IOException exception)
        {
            loaded = null;
            failure = exception.Message;
            return false;
        }
    }
}
