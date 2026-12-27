using Cade.Application.Intake.Commands;

namespace Cade.Application.Panel.Commands;

public abstract record TaskNote(DateTimeOffset At, string Text)
{
    public sealed record FromCade(DateTimeOffset At, string Text) : TaskNote(At, Text);

    // Text is the argument of the command, and empty for a command without one.
    public sealed record FromOwner(DateTimeOffset At, OwnerCommandKind Command, string Text) : TaskNote(At, Text);
}
