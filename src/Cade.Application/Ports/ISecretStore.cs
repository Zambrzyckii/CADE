using System.Diagnostics.CodeAnalysis;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports;

public interface ISecretStore
{
    SecretSet Read();

    bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure);
}
