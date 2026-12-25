using Cade.Application.Ports;
using Cade.Application.Secrets;

namespace Cade.Panel.Security;

// The one way from an exception of the panel to a text that may be logged or answered. It never throws, because a throw from
// a hosted service stops the host, and one from a request reaches the log of Kestrel as it is.
internal sealed class FailureText([FromKeyedServices(SecretStores.Postgres)] ISecretStore secretStore)
{
    // For a log. A bug is found by its type and its stack.
    public string Of(Exception exception) => Redacted(exception, static failure => failure.ToString());

    // For an answer, which never holds a stack.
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
            // A pattern of the redaction can time out. A text that was not redacted is left out.
        }

        return exception.GetType().Name;
    }
}
