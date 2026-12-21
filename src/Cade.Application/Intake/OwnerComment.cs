using System.Text;

namespace Cade.Application.Intake;

public abstract record OwnerComment
{
    public const int MaxTextBytes = 8 * 1024;

    private const string RetryWord = "/retry";
    private const string FixWord = "/fix";
    private const string ApproveWord = "/approve";
    private const string RejectWord = "/reject";

    // The first word of the trimmed body decides. The size limit comes first, so a body over MaxTextBytes in UTF-8 is
    // Invalid whatever its first word.
    public static OwnerComment Parse(string body)
    {
        if (Encoding.UTF8.GetByteCount(body) > MaxTextBytes)
        {
            return new InvalidComment("the comment is over 8 KiB");
        }

        var trimmed = body.Trim();
        var parts = trimmed.Split((char[]?)null, 2);
        var word = parts[0];
        var rest = parts.Length > 1 ? parts[1].Trim() : "";

        return word switch
        {
            RetryWord => new RetryComment(rest),
            FixWord when rest.Length == 0 => new InvalidComment("/fix needs a description of the change"),
            FixWord => new FixComment(rest),
            ApproveWord when rest.Length == 0 => new ApproveComment(),
            ApproveWord => new InvalidComment("/approve takes no argument"),
            RejectWord when rest.Length == 0 => new InvalidComment("/reject needs a reason"),
            RejectWord => new RejectComment(rest),
            _ when word.StartsWith('/') => new UnknownComment(word),
            _ => new PlainComment(trimmed),
        };
    }
}
