using System.Text;
using Cade.Application.Intake.OwnerComments;
using Cade.Application.Outbox;

namespace Cade.Application.Intake.Commands;

public static class CommandText
{
    internal const string MarkerRefusal = "The text cannot hold a marker of CADE.";
    internal const string SizeRefusal = "The text is too long. A comment takes 8 KiB.";
    private const string SlashRefusal = "An answer cannot start with a slash, because CADE would read it as a command.";
    private const string MismatchRefusal = "CADE would not read this text as the command you chose.";

    public static CommandDraft Compose(OwnerCommandKind kind, string text)
    {
        var said = text.Trim();
        if (said.Length == 0 && EmptyTextRefusal(kind) is { } missing)
        {
            return new CommandDraft.Refused(missing);
        }

        var comment = CommentOf(kind, said);
        if (comment.Contains(OutboxMarker.Prefix, StringComparison.Ordinal))
        {
            return new CommandDraft.Refused(MarkerRefusal);
        }

        if (Encoding.UTF8.GetByteCount(comment) > OwnerComment.MaxTextBytes)
        {
            return new CommandDraft.Refused(SizeRefusal);
        }

        if (OwnerComment.Parse(comment) != ReadingOf(kind, said))
        {
            return new CommandDraft.Refused(kind == OwnerCommandKind.Answer ? SlashRefusal : MismatchRefusal);
        }

        return new CommandDraft.Ready(comment);
    }

    private static string? EmptyTextRefusal(OwnerCommandKind kind) => kind switch
    {
        OwnerCommandKind.Answer => "Write the answer first.",
        OwnerCommandKind.Retry => null,
        OwnerCommandKind.Fix => "Say what to fix first.",
        OwnerCommandKind.Approve => null,
        OwnerCommandKind.Reject => "A rejection needs a reason.",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static string CommentOf(OwnerCommandKind kind, string said) => kind switch
    {
        OwnerCommandKind.Answer => said,
        OwnerCommandKind.Retry => said.Length == 0 ? "/retry" : $"/retry {said}",
        OwnerCommandKind.Fix => $"/fix {said}",
        OwnerCommandKind.Approve => "/approve",
        OwnerCommandKind.Reject => $"/reject {said}",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static OwnerComment ReadingOf(OwnerCommandKind kind, string said) => kind switch
    {
        OwnerCommandKind.Answer => new PlainComment(said),
        OwnerCommandKind.Retry => new RetryComment(said),
        OwnerCommandKind.Fix => new FixComment(said),
        OwnerCommandKind.Approve => new ApproveComment(),
        OwnerCommandKind.Reject => new RejectComment(said),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
