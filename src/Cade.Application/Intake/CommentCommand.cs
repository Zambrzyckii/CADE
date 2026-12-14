using System.Text;

namespace Cade.Application.Intake;

public abstract record CommentCommand
{
    public const int MaxTextBytes = 8 * 1024;

    private const string RetryWord = "/retry";
    private const string FixWord = "/fix";

    // The first word of the trimmed body decides. "/retry" is Retry with the rest of the body, trimmed, possibly empty.
    // "/fix" is Fix with the rest, or Invalid when the rest is empty. Any other first word that starts with '/' is Unknown.
    // Anything else is Plain with the trimmed body. A body over MaxTextBytes in UTF-8 is Invalid.
    public static CommentCommand Parse(string body)
    {
        if (Encoding.UTF8.GetByteCount(body) > MaxTextBytes)
        {
            return new InvalidCommand("the comment is over 8 KiB");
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
            RetryWord => new RetryCommand(rest),
            FixWord when rest.Length == 0 => new InvalidCommand("/fix needs a description of the change"),
            FixWord => new FixCommand(rest),
            _ when word.StartsWith('/') => new UnknownCommand(word),
            _ => new PlainComment(trimmed),
        };
    }
}

public sealed record RetryCommand(string Hint) : CommentCommand;

public sealed record FixCommand(string Request) : CommentCommand;

public sealed record PlainComment(string Text) : CommentCommand;

public sealed record UnknownCommand(string Word) : CommentCommand;

public sealed record InvalidCommand(string Reason) : CommentCommand;
