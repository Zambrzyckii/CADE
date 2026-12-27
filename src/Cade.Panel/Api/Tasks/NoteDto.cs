using Cade.Application.Intake.Commands;
using Cade.Application.Panel.Commands;
using Cade.Panel.Api.Runs;

namespace Cade.Panel.Api.Tasks;

// Who is "cade" or "you". Command is the kind of a line of the owner and null for a note of CADE.
internal sealed record NoteDto(string Who, DateTimeOffset At, string? Command, string Text)
{
    private const string OwnerAuthor = "you";

    public static NoteDto For(TaskNote note) => note switch
    {
        TaskNote.FromCade cade => new NoteDto(Who: RoleWords.CadeAuthor, At: cade.At, Command: null, Text: cade.Text),
        TaskNote.FromOwner owner => ForOwner(owner),
        _ => throw new ArgumentOutOfRangeException(nameof(note), note, "Unknown note."),
    };

    private static NoteDto ForOwner(TaskNote.FromOwner note) => new(
        Who: OwnerAuthor,
        At: note.At,
        Command: OwnerCommandKindNames.Name(note.Command),
        Text: note.Text);
}
