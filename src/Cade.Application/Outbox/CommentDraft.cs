using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

internal static class CommentDraft
{
    // A stage prepares the comment it writes with a transition here, so that PostCommentHandler, which keeps the same
    // check as the outbox boundary, never refuses a stage comment and leaves the task waiting without one. The reason
    // passed to withheld never holds the body.
    public static string Prepare(string body, SecretSet secrets, Func<string, string> withheld)
    {
        var redacted = secrets.Redact(body);
        return CommentChecks.Check(redacted, secrets) is { } refusal ? withheld(refusal.Reason) : redacted;
    }
}
