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

        string Assemble(string taskText, string list) =>
            string.Join('\n', head) + "\n" + taskText + "\n\n## What changed\n\n" + list + "\n" + string.Join('\n', evidence) + "\n";

        var files = changes?.Files.Select(Describe).ToList();
        var fixedBytes = Bytes(Assemble("", ""));
        var listMinimum = files is null ? Bytes(NotRecorded) : Bytes(ChangeList(files, 0));
        var textBudget = Math.Max(0, CommentText.MaxBytes - fixedBytes - listMinimum);
        var shown = Bytes(text) <= textBudget
            ? text
            : string.Create(CultureInfo.InvariantCulture, $"The task text is {Bytes(text)} bytes, too long to show here. It is in the task file.");

        var listBudget = CommentText.MaxBytes - Bytes(Assemble(shown, ""));
        return Assemble(shown, files is null ? NotRecorded : ChangeList(files, listBudget));
    }

    private static int Bytes(string text) => Encoding.UTF8.GetByteCount(text);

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
        var path = OneLine(file.Path);
        return file.Rename is { } rename
            ? $"{letter} {path} {counts} from {OneLine(rename.OldPath)}"
            : $"{letter} {path} {counts}";
    }

    private static string OneLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ');

    private static string Row(string field, string cell) => $"| {Cell(field)} | {cell} |";

    private static string Cell(string text) => OneLine(Shorten(text.Replace("|", "\\|"), MaxCellBytes));

    private static string QuotedCell(string text)
    {
        var cleaned = text.Replace('|', PipeLookalike).Replace('\r', ' ').Replace('\n', ' ');
        var shortened = Shorten(cleaned, MaxCellBytes);
        var span = CommentText.InlineCode(shortened);
        var fences = Bytes(span) - Bytes(shortened);
        return Bytes(span) > MaxCellBytes ? CommentText.InlineCode(Shorten(cleaned, Math.Max(0, MaxCellBytes - fences))) : span;
    }

    private static string Shorten(string text, int maxBytes)
    {
        if (Bytes(text) <= maxBytes)
        {
            return text;
        }

        var marker = $" [cut at {MaxCellBytes.ToString(CultureInfo.InvariantCulture)} bytes]";
        var kept = new StringBuilder();
        var size = Bytes(marker);
        foreach (var rune in text.EnumerateRunes())
        {
            size += rune.Utf8SequenceLength;
            if (size > maxBytes)
            {
                break;
            }

            kept.Append(rune.ToString());
        }

        return kept + marker;
    }

    private static string WithState(TreeVersion tree) =>
        tree.Sha + (tree.State == WorkingTreeState.Dirty ? " (dirty)" : "");
}
