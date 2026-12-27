using Cade.Application.Intake.Commands;
using Cade.Application.Intake.OwnerComments;

namespace Cade.Tests.Application.Intake.Commands;

public sealed class CommandTextTests
{
    private const string SlashRefusal = "An answer cannot start with a slash, because CADE would read it as a command.";

    public static TheoryData<OwnerCommandKind, string, OwnerComment> Composed => new()
    {
        { OwnerCommandKind.Answer, " Use the second file. ", new PlainComment("Use the second file.") },
        { OwnerCommandKind.Retry, "", new RetryComment("") },
        { OwnerCommandKind.Retry, "Use the new API.\nKeep the name.", new RetryComment("Use the new API.\nKeep the name.") },
        { OwnerCommandKind.Fix, "rename the field", new FixComment("rename the field") },
        { OwnerCommandKind.Approve, "any text", new ApproveComment() },
        { OwnerCommandKind.Reject, "too many issues", new RejectComment("too many issues") },
    };

    public static TheoryData<OwnerCommandKind, string, string> Misread => new()
    {
        { OwnerCommandKind.Answer, "", "Write the answer first." },
        { OwnerCommandKind.Answer, "/retry now", SlashRefusal },
        { OwnerCommandKind.Answer, "/unknown", SlashRefusal },
        { OwnerCommandKind.Answer, "Use it.\n<!-- cade key=1 -->", "The text cannot hold a marker of CADE." },
        { OwnerCommandKind.Answer, new string('a', 9 * 1024), "The text is too long. A comment takes 8 KiB." },
        { OwnerCommandKind.Fix, "  \n ", "Say what to fix first." },
        { OwnerCommandKind.Reject, "", "A rejection needs a reason." },
    };

    [Theory]
    [MemberData(nameof(Composed))]
    public void A_composed_command_parses_to_its_kind(OwnerCommandKind kind, string text, OwnerComment read)
    {
        var ready = Assert.IsType<CommandDraft.Ready>(CommandText.Compose(kind, text));

        Assert.Equal(read, OwnerComment.Parse(ready.Comment));
    }

    [Theory]
    [MemberData(nameof(Misread))]
    public void A_text_the_poller_would_misread_is_refused(OwnerCommandKind kind, string text, string reason) =>
        Assert.Equal(new CommandDraft.Refused(reason), CommandText.Compose(kind, text));
}
