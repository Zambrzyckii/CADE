using Cade.Application.Panel;
using Cade.Application.Panel.Commands;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Tasks;
using Cade.Panel.Api.Tasks;

namespace Cade.Tests.Panel.Api.Tasks;

public sealed class ConversationNotesTests
{
    private const string FirstRun = "sample-20261228095500";
    private const string SecondRun = "sample-20261228095500-fix-1";
    private const int Attempt = 2;

    [Fact]
    public void A_run_without_a_document_gives_no_note()
    {
        TaskNote[] notes = [FromCade(Clock(10, 0)), FromCade(Clock(10, 10))];
        RunRow[] runs = [Run(FirstRun, RunKind.Implement, Clock(9, 55), minutes: 10, document: null)];

        var conversation = ConversationNotes.Of(notes, runs);

        Assert.Equal([CadeNote(Clock(10, 0)), CadeNote(Clock(10, 10))], conversation);
    }

    [Fact]
    public void A_note_of_an_agent_stands_before_the_first_later_note()
    {
        TaskNote[] notes = [FromCade(Clock(10, 0)), FromCade(Clock(10, 10))];
        RunRow[] runs =
        [
            Run(FirstRun, RunKind.Implement, Clock(9, 55), minutes: 10, AgentDocumentOutcome.Kept),
            Run(SecondRun, RunKind.Fix, Clock(10, 8), minutes: 12, AgentDocumentOutcome.Linked),
        ];

        var conversation = ConversationNotes.Of(notes, runs);

        NoteDto[] expected =
        [
            CadeNote(Clock(10, 0)),
            AgentNote(Clock(10, 5), FirstRun, "kept"),
            CadeNote(Clock(10, 10)),
            AgentNote(Clock(10, 20), SecondRun, "linked"),
        ];
        Assert.Equal(expected, conversation);
    }

    [Fact]
    public void The_order_of_the_other_notes_is_kept()
    {
        TaskNote[] notes = [FromCade(Clock(10, 10)), FromCade(Clock(10, 0))];
        RunRow[] runs = [Run(FirstRun, RunKind.Implement, Clock(9, 55), minutes: 10, AgentDocumentOutcome.Kept)];

        var conversation = ConversationNotes.Of(notes, runs);

        NoteDto[] expected = [AgentNote(Clock(10, 5), FirstRun, "kept"), CadeNote(Clock(10, 10)), CadeNote(Clock(10, 0))];
        Assert.Equal(expected, conversation);
    }

    private static DateTimeOffset Clock(int hour, int minute) =>
        new(year: 2026, month: 12, day: 28, hour: hour, minute: minute, second: 0, offset: TimeSpan.Zero);

    private static TaskNote.FromCade FromCade(DateTimeOffset at) => new(at, "CADE started.");

    private static NoteDto CadeNote(DateTimeOffset at) =>
        new(Who: "cade", At: at, Command: null, Text: "CADE started.", Document: null);

    private static NoteDto AgentNote(DateTimeOffset at, string run, string outcome) => new(
        Who: "agent",
        At: at,
        Command: null,
        Text: string.Empty,
        Document: new DocumentNoteDto(Role: "writer", Run: run, Attempt: Attempt, Outcome: outcome));

    private static RunRow Run(
        string id, RunKind kind, DateTimeOffset startedAt, int minutes, AgentDocumentOutcome? document) => new(
        Id: RunId.Parse(id),
        Kind: kind,
        Task: new TaskKey(1),
        TaskId: TaskId.Parse("sample"),
        TaskTitle: "Add a sample thing",
        Issue: null,
        Repository: RepositoryId.Parse("test/sample"),
        Attempt: Attempt,
        Job: null,
        Model: "test-model",
        StartedAt: startedAt,
        Duration: TimeSpan.FromMinutes(minutes),
        Outcome: RunOutcome.Committed,
        Error: null,
        CostUsd: null,
        Turns: null,
        ToolCalls: 0,
        RecordPath: "record.json",
        Verification: null,
        VerifiedAt: null,
        Verdict: null,
        Question: null,
        AskedAt: null,
        HasSplit: false,
        Document: document);
}
