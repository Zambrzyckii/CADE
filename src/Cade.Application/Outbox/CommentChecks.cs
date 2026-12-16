using System.Globalization;
using System.Text;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public static class CommentChecks
{
    // The reasons a body may not be posted as a comment, in the order they are checked. Null when it may be posted.
    // The reason never holds the body.
    public static CommentRefusal? Check(string body, SecretSet secrets)
    {
        var held = SecretScanPolicy.NeedlesFor(secrets)
            .FirstOrDefault(needle => body.Contains(needle.Text, StringComparison.Ordinal));
        if (held is not null)
        {
            return new CommentRefusal($"it contains {held.Label}", held);
        }

        var bytes = Encoding.UTF8.GetByteCount(body);
        if (bytes > CommentText.MaxBytes)
        {
            return new CommentRefusal($"it has {bytes.ToString(CultureInfo.InvariantCulture)} bytes", null);
        }

        return body.Contains(OutboxMarker.Prefix, StringComparison.Ordinal)
            ? new CommentRefusal("it contains a CADE marker", null)
            : null;
    }
}

public sealed record CommentRefusal(string Reason, SecretNeedle? Secret)
{
    public string Message => $"Comment held back, {Reason}.";
}
