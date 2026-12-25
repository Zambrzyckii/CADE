using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

internal static class CommentDraft
{
    /// <summary>
    /// Gives the redacted body, or the result of withheld when the check refuses that body.
    /// The reason passed to withheld never holds the body.
    /// </summary>
    public static string Prepare(string body, SecretSet secrets, Func<string, string> withheld)
    {
        var redacted = secrets.Redact(body);
        return CommentChecks.Check(redacted, secrets) is { } refusal ? withheld(refusal.Reason) : redacted;
    }
}
