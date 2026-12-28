using Cade.Application.Intake.Commands;
using Cade.Application.Intake.OwnerComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;

namespace Cade.Tests.Application.Outbox.Comments;

public sealed class OwnerCommentTextTests
{
    private const string CommandRefusal =
        "CADE would read this text as a command. A command goes through the form of its task.";

    [Fact]
    public void A_plain_text_is_ready_and_trimmed()
    {
        var draft = OwnerCommentText.Compose("  Looks good.\nShip it.  \n");

        Assert.Equal(new CommandDraft.Ready("Looks good.\nShip it."), draft);
    }

    [Theory]
    [InlineData("/retry")]
    [InlineData("/fix use the other file")]
    [InlineData("/approve")]
    public void A_text_that_reads_as_a_command_is_refused(string text)
    {
        var draft = OwnerCommentText.Compose(text);

        Assert.Equal(new CommandDraft.Refused(CommandRefusal), draft);
    }

    [Fact]
    public void A_marker_an_empty_and_a_long_text_are_refused()
    {
        var marker = OwnerCommentText.Compose($"Done. {OutboxMarker.Prefix} key=x -->");
        var empty = OwnerCommentText.Compose("   ");
        var tooLong = OwnerCommentText.Compose(new string('a', OwnerComment.MaxTextBytes + 1));

        Assert.Equal(new CommandDraft.Refused("The text cannot hold a marker of CADE."), marker);
        Assert.Equal(new CommandDraft.Refused("Write the comment first."), empty);
        Assert.Equal(new CommandDraft.Refused("The text is too long. A comment takes 8 KiB."), tooLong);
    }
}
