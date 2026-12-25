using Cade.Application.Ports;
using Cade.Application.Secrets;

namespace Cade.Panel.Security;

/// <summary>
/// Never throws, because a throw from a hosted service stops the host.
/// A throw from a request would reach the log of Kestrel as it is.
/// </summary>
internal sealed class FailureText([FromKeyedServices(SecretStores.Postgres)] ISecretStore secretStore)
{
    /// <summary>For a log only, because the text holds the stack.</summary>
    public string Of(Exception exception) => Redacted(exception, static failure => failure.ToString());

    public string MessageOf(Exception exception) => Redacted(exception, static failure => failure.Message);

    private string Redacted(Exception exception, Func<Exception, string> textOf)
    {
        try
        {
            if (secretStore.TryRead(out var secrets, out _))
            {
                return secrets.Redact(textOf(exception));
            }
        }
        catch (Exception)
        {
        }

        return exception.GetType().Name;
    }
}
