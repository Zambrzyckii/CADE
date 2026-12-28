using Cade.Application.Intake.Commands;
using Cade.Application.Panel;
using Cade.Application.Panel.Commands;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Panel.Api.Runs;

namespace Cade.Panel.Api.Tasks;

// Who is "cade", "you" or "agent". Document is there only for a note of an agent.
internal sealed record NoteDto(string Who, DateTimeOffset At, string? Command, string Text, DocumentNoteDto? Document)
{
    private const string OwnerAuthor = "you";

    public static NoteDto For(TaskNote note) => note switch
    {
        TaskNote.FromCade cade => ForCade(cade),
        TaskNote.FromOwner owner => ForOwner(owner),
        _ => throw new ArgumentOutOfRangeException(nameof(note), note, "Unknown note."),
    };

    public static NoteDto ForAgent(RunRow run, AgentDocumentOutcome outcome) => new(
        Who: RoleWords.AgentAuthor,
        At: run.StartedAt + run.Duration,
        Command: null,
        Text: string.Empty,
        Document: new DocumentNoteDto(
            Role: RoleWords.RoleOf(run.Kind),
            Run: run.Id.Value,
            Attempt: run.Attempt,
            Outcome: AgentDocumentOutcomeNames.Name(outcome)));

    private static NoteDto ForCade(TaskNote.FromCade note) => new(
        Who: RoleWords.CadeAuthor,
        At: note.At,
        Command: null,
        Text: note.Text,
        Document: null);

    private static NoteDto ForOwner(TaskNote.FromOwner note) => new(
        Who: OwnerAuthor,
        At: note.At,
        Command: OwnerCommandKindNames.Name(note.Command),
        Text: note.Text,
        Document: null);
}
