using System.Globalization;
using System.Text;
using Cade.Application.Intake;
using Cade.Application.Verification.Changes;
using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

public static class PullRequestBody
{
    private const string NotReported = "not reported";
    private const string NotRecorded = "Not recorded.";
    private const char PipeLookalike = '\u00A6';
    private const int MaxCellBytes = 1_024;

    public static string Build(
        TaskSpec task, int? issue, ChangeSet? changes, RunIdentity identity, RunProvenance provenance, AgentTelemetry agent,
        IReadOnlyList<StageNote> notes)
    {
        var parts = Compose(
            task: task, issue: issue, changes: changes, identity: identity, provenance: provenance, agent: agent, notes: notes);
        var (taskText, list) = Fit(parts, CommentText.MaxBytes);
        return Assemble(parts, taskText: taskText, list: list);
    }

    private static BodyParts Compose(
        TaskSpec task, int? issue, ChangeSet? changes, RunIdentity identity, RunProvenance provenance, AgentTelemetry agent,
        IReadOnlyList<StageNote> notes)
    {
        var kind = task.Kind.ToString().ToLowerInvariant();
        var rows = new (string Field, string Value)[]
        {
            ("Kind", kind),
            ("Run", identity.Run.Value),
            ("Base commit", identity.BaseCommit?.Value ?? ""),
            ("CADE commit", WithState(provenance.HarnessVersion.RepositoryTree)),
            ("Harness tree", WithState(provenance.HarnessVersion.HarnessTree)),
            (provenance.AgentVersion.CliName, provenance.AgentVersion.Version),
            ("Model", provenance.Model),
            ("Image", provenance.ImageId),
            ("Runtime", provenance.Runtime),
            ("Turns", agent.Finished?.NumTurns.ToString(CultureInfo.InvariantCulture) ?? NotReported),
            ("Cost (USD, estimate)", agent.Finished?.TotalCostUsd?.ToString(CultureInfo.InvariantCulture) ?? NotReported),
        };

        var head = new List<string>();
        string text;
        if (issue is { } number)
        {
            head.Add(string.Create(CultureInfo.InvariantCulture, $"Closes #{number}"));
            head.Add("");
            text = string.Create(
                CultureInfo.InvariantCulture, $"The task is issue #{number}, with the answers and hints in its comments.");
        }
        else
        {
            text = task.Body.Trim();
        }

        head.Add("## Task");
        head.Add("");
        head.Add($"Kind: {kind}.");
        head.Add("");

        var evidence = new List<string> { "", "## Evidence", "", "| Field | Value |", "|---|---|" };
        evidence.AddRange(rows.Select(r => Row(r.Field, Cell(r.Value))));
        evidence.AddRange(notes.Select(note => Row(note.Stage, note.IsCadeText ? Cell(note.Result) : QuotedCell(note.Result))));

        var files = changes?.Files.Select(Describe).ToList();
        return new BodyParts(Head: head, TaskText: text, Files: files, Evidence: evidence);
    }

    private static string WithState(TreeVersion tree) =>
        tree.Sha + (tree.State == WorkingTreeState.Dirty ? " (dirty)" : "");

    private static string Row(string field, string cell) => $"| {Cell(field)} | {cell} |";

    private static string Cell(string text) => Text.OneLine(Text.Shorten(text.Replace("|", "\\|"), MaxCellBytes));

    private static string QuotedCell(string text)
    {
        var cleaned = Text.OneLine(text.Replace('|', PipeLookalike));
        var shortened = Text.Shorten(cleaned, MaxCellBytes);
        var span = CommentText.InlineCode(shortened);
        var fences = Bytes(span) - Bytes(shortened);
        return Bytes(span) > MaxCellBytes
            ? CommentText.InlineCode(Text.Shorten(cleaned, Math.Max(0, MaxCellBytes - fences)))
            : span;
    }

    private static int Bytes(string text) => Encoding.UTF8.GetByteCount(text);

    private static string Describe(FileChange file)
    {
        var letter = file.Kind switch
        {
            ChangeKind.Added => 'A',
            ChangeKind.Modified => 'M',
            ChangeKind.Deleted => 'D',
            ChangeKind.Renamed => 'R',
            _ => throw new ArgumentOutOfRangeException(nameof(file), file.Kind, "Unknown change kind."),
        };

        var counts = file.IsBinary
            ? "(binary)"
            : string.Create(CultureInfo.InvariantCulture, $"(+{file.AddedLines.Count} -{file.RemovedLines.Count})");
        var path = Text.OneLine(file.Path);
        return file.Rename is { } rename
            ? $"{letter} {path} {counts} from {Text.OneLine(rename.OldPath)}"
            : $"{letter} {path} {counts}";
    }

    /// <summary>
    /// The budget of the task text reserves the shortest list, so a task text that is shown never pushes the body past maxBytes.
    /// The budget of the list is measured after the text is placed, so the list gets every byte a short or replaced text leaves.
    /// </summary>
    private static (string TaskText, string List) Fit(BodyParts parts, int maxBytes)
    {
        var fixedBytes = Bytes(Assemble(parts, taskText: "", list: ""));
        var listMinimum = parts.Files is null ? Bytes(NotRecorded) : Bytes(ChangeList(parts.Files, 0));
        var textBudget = Math.Max(0, maxBytes - fixedBytes - listMinimum);
        var shown = Bytes(parts.TaskText) <= textBudget
            ? parts.TaskText
            : string.Create(
                CultureInfo.InvariantCulture,
                $"The task text is {Bytes(parts.TaskText)} bytes, too long to show here. It is in the task file.");

        var listBudget = maxBytes - Bytes(Assemble(parts, taskText: shown, list: ""));
        return (shown, parts.Files is null ? NotRecorded : ChangeList(parts.Files, listBudget));
    }

    private static string Assemble(BodyParts parts, string taskText, string list) =>
        string.Join('\n', parts.Head) + "\n" + taskText + "\n\n## What changed\n\n" + list + "\n" +
        string.Join('\n', parts.Evidence) + "\n";

    private static string ChangeList(List<string> all, int budget)
    {
        var everything = string.Join('\n', all);
        var overhead = Bytes(CommentText.Fenced(everything)) - Bytes(everything);
        var marker = MoreFiles(all.Count);
        var room = budget - overhead - Bytes(marker) - 1;

        var kept = new List<string>();
        var used = 0;
        foreach (var line in all)
        {
            var size = Bytes(line) + (kept.Count == 0 ? 0 : 1);
            if (used + size > room)
            {
                break;
            }

            used += size;
            kept.Add(line);
        }

        if (kept.Count < all.Count)
        {
            kept.Add(MoreFiles(all.Count - kept.Count));
        }

        return CommentText.Fenced(string.Join('\n', kept));
    }

    private static string MoreFiles(int count) => string.Create(CultureInfo.InvariantCulture, $"and {count} more files");

    private sealed record BodyParts(
        IReadOnlyList<string> Head, string TaskText, List<string>? Files, IReadOnlyList<string> Evidence);
}
