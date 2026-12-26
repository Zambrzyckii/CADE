using System.Diagnostics.CodeAnalysis;
using Cade.Application.Ports;
using Cade.Domain.Secrets;

namespace Cade.Tests.Worker.Hosting.Loops;

internal sealed class NoSecrets : ISecretStore
{
    public SecretSet Read() => throw new NotSupportedException();

    public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure) =>
        throw new NotSupportedException();
}
