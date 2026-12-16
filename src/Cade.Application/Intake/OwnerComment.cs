using System.Text;

namespace Cade.Application.Intake;

public abstract record OwnerComment
{
    public const int MaxTextBytes = 8 * 1024;

    private const string RetryWord = "/retry";
    private const string FixWord = "/fix";

    // The first word of the trimmed body decides. "/retry" is Retry with the rest of the body, trimmed, possibly empty.
    // "/fix" is Fix with the rest, or Invalid when the rest is empty. Any other first word that starts with '/' is Unknown.
    // Anything else is Plain with the trimmed body. A body over MaxTextBytes in UTF-8 is Invalid.
    public static OwnerComment Parse(string body)
    {
        if (Encoding.UTF8.GetByteCount(body) > MaxTextBytes)
        {
            return new InvalidComment("the comment is over 8 KiB");
        }

        var trimmed = body.Trim();
        var end = 0;
        while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end]))
        {
            end++;
        }

        var word = trimmed[..end];
        var rest = trimmed[end..].Trim();

        return word switch
        {
            RetryWord => new RetryComment(rest),
            FixWord when rest.Length == 0 => new InvalidComment("/fix needs a description of the change"),
            FixWord => new FixComment(rest),
            _ when word.StartsWith('/') => new UnknownComment(word),
            _ => new PlainComment(trimmed),
        };
    }
}
