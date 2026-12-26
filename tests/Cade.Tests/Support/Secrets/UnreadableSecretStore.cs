using System.Diagnostics.CodeAnalysis;
using Cade.Application.Ports;
using Cade.Domain.Secrets;

namespace Cade.Tests.Support.Secrets;

internal sealed class UnreadableSecretStore : ISecretStore
{
    public SecretSet Read() => throw new IOException("secrets file is gone");

    public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
    {
        loaded = null;
        failure = "secrets file is gone";
        return false;
    }
}
