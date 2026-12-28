using System.Text;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.OwnerComments;

namespace Cade.Application.Outbox.Comments;

public static class OwnerCommentText
{
    private const string EmptyRefusal = "Write the comment first.";
    private const string CommandRefusal =
        "CADE would read this text as a command. A command goes through the form of its task.";

    public static CommandDraft Compose(string text)
    {
        var said = text.Trim();
        if (said.Length == 0)
        {
            return new CommandDraft.Refused(EmptyRefusal);
        }

        if (said.Contains(OutboxMarker.Prefix, StringComparison.Ordinal))
        {
            return new CommandDraft.Refused(CommandText.MarkerRefusal);
        }

        if (Encoding.UTF8.GetByteCount(said) > OwnerComment.MaxTextBytes)
        {
            return new CommandDraft.Refused(CommandText.SizeRefusal);
        }

        if (OwnerComment.Parse(said) is not PlainComment)
        {
            return new CommandDraft.Refused(CommandRefusal);
        }

        return new CommandDraft.Ready(said);
    }
}
