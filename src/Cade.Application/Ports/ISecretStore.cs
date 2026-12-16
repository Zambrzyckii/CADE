using Cade.Domain.Secrets;

namespace Cade.Application.Ports;

public interface ISecretStore
{
    SecretSet Read();
}
