using Cade.Application.Ports;
using Cade.Application.Secrets;

namespace Cade.Panel.Security;

/// <summary>
/// The one way from an exception of the panel to a text that may be logged or answered.
/// It never throws, because a throw from a hosted service stops the host.
/// A throw from a request would reach the log of Kestrel as it is.
/// </summary>
internal sealed class FailureText([FromKeyedServices(SecretStores.Postgres)] ISecretStore secretStore)
{
    /// <summary>The text for a log, with the type and the stack by which a bug is found.</summary>
    public string Of(Exception exception) => Redacted(exception, static failure => failure.ToString());

    /// <summary>The text for an answer, which never holds a stack.</summary>
    public string MessageOf(Exception exception) => Redacted(exception, static failure => failure.Message);

    /// <summary>
    /// A text that could not be redacted is left out, and only the name of the type is given.
    /// That covers a throw of the redaction too, because one of its patterns can time out.
    /// </summary>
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
