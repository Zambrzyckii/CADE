using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Comments;

internal static class CommentDraft
{
    /// <summary>The reason passed to withheld never holds the body.</summary>
    public static string Prepare(string body, SecretSet secrets, Func<string, string> withheld)
    {
        var redacted = secrets.Redact(body);
        return CommentChecks.Check(redacted, secrets) is { } refusal ? withheld(refusal.Reason) : redacted;
    }
}
