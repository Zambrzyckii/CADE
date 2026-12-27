using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Outbox.Commands;

public sealed class CommandMarkerTests
{
    private const string Text = "Use the second file.";

    private static readonly TaskKey Asked = new(12);
    private static readonly string Key = OutboxKeys.For(
        Asked, 2, OutboxActionType.PostCommand, OutboxPurpose.For("form", "first"));

    private static readonly string Command = $"{Text}\n\n{CommandMarker.ForKey(Key)}";

    [Fact]
    public void A_body_without_a_marker_is_the_owners_text()
    {
        const string body = "Use the second file.\nKeep its name.\n";

        Assert.Equal(body, CommandMarker.OwnerText(body, Asked, 2));
    }

    [Fact]
    public void A_command_of_the_attempt_loses_the_line_of_its_marker() =>
        Assert.Equal(Text, CommandMarker.OwnerText(Command, Asked, 2));

    [Fact]
    public void A_command_of_another_attempt_or_task_is_not_the_owners()
    {
        Assert.Null(CommandMarker.OwnerText(Command, Asked, 20));
        Assert.Null(CommandMarker.OwnerText(Command, Asked, 1));
        Assert.Null(CommandMarker.OwnerText(Command, new TaskKey(1), 2));
    }

    [Fact]
    public void A_comment_of_cade_is_not_the_owners() =>
        Assert.Null(CommandMarker.OwnerText($"{Text}\n\n{OutboxMarker.ForKey(Key)}", Asked, 2));
}
