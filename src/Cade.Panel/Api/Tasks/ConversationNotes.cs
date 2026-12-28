using Cade.Application.Panel;
using Cade.Application.Panel.Commands;

namespace Cade.Panel.Api.Tasks;

internal static class ConversationNotes
{
    public static IReadOnlyList<NoteDto> Of(IReadOnlyList<TaskNote> notes, IReadOnlyList<RunRow> runs)
    {
        var ofAgents = runs.SelectMany(NotesOf).ToLookup(agent => PlaceOf(agent, notes));
        var upToTheLast = notes.SelectMany((note, place) => ofAgents[place].Append(NoteDto.For(note)));

        return [.. upToTheLast, .. ofAgents[notes.Count]];
    }

    private static IEnumerable<NoteDto> NotesOf(RunRow run) =>
        run.Document is { } outcome ? [NoteDto.ForAgent(run, outcome)] : [];

    private static int PlaceOf(NoteDto agent, IReadOnlyList<TaskNote> notes) =>
        notes.TakeWhile(note => note.At <= agent.At).Count();
}
