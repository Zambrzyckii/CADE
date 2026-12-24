using Cade.Application.Ports;
using Cade.Application.Secrets;

namespace Cade.Panel.Security;

// The one way from an exception of the panel to a text that may be logged. It never throws, because a throw from a hosted
// service stops the host, and one from a request reaches the log of Kestrel as it is.
internal sealed class FailureText([FromKeyedServices(SecretStores.Postgres)] ISecretStore secretStore)
{
    public string Of(Exception exception)
    {
        try
        {
            if (secretStore.TryRead(out var secrets, out _))
            {
                return secrets.Redact(exception.Message);
            }
        }
        catch (Exception)
        {
            // A pattern of the redaction can time out. A text that was not redacted is left out.
        }

        return exception.GetType().Name;
    }
}
