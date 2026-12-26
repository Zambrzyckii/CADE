using System.Diagnostics.CodeAnalysis;
using Cade.Application.Ports;
using Cade.Domain.Secrets;

namespace Cade.Tests.Support.Secrets;

internal sealed class FixedSecretStore(SecretSet secrets) : ISecretStore
{
    public SecretSet Read() => secrets;

    public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
    {
        loaded = secrets;
        failure = null;
        return true;
    }
}
