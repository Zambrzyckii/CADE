using System.Globalization;
using System.Text;
using Cade.Application.Intake;
using Cade.Application.Verification;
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

    public static string Build(
        TaskSpec task, int? issue, ChangeSet? changes, RunIdentity identity, RunProvenance provenance, AgentTelemetry agent,
        IReadOnlyList<StepNote> notes)
    {
        var kind = task.Kind.ToString().ToLowerInvariant();
        var rows = new (string Field, string Value)[]
        {
            ("Kind", kind),
            ("Run", identity.Run.Value),
            ("Base commit", identity.BaseCommit?.Value ?? ""),
            ("CADE commit", WithState(provenance.Harness.Repository)),
            ("Harness tree", WithState(provenance.Harness.Harness)),
            ("Claude Code", provenance.Agent.Version),
            ("Model", provenance.Model),
            ("Image", provenance.ImageId),
            ("Runtime", provenance.Runtime),
            ("Turns", agent.Finished?.NumTurns.ToString(CultureInfo.InvariantCulture) ?? NotReported),
            ("Cost (USD, estimate)", agent.Finished?.TotalCostUsd?.ToString(CultureInfo.InvariantCulture) ?? NotReported),
        };

        var lines = new List<string>();
        if (issue is { } number)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Closes #{number}"));
            lines.Add("");
        }

        lines.Add("## Task");
        lines.Add("");
        lines.Add($"Kind: {kind}.");
        lines.Add("");
        lines.Add(issue is { } reference
            ? string.Create(CultureInfo.InvariantCulture, $"The task is issue #{reference}, with the answers and hints in its comments.")
            : task.Body.Trim());
        lines.Add("");
        lines.Add("## What changed");
        lines.Add("");

        var evidence = new List<string> { "", "## Evidence", "", "| Field | Value |", "|---|---|" };
        evidence.AddRange(rows.Select(r => Row(r.Field, Cell(r.Value))));
        evidence.AddRange(notes.Select(note => Row(note.Step, note.Quoted ? QuotedCell(note.Result) : Cell(note.Result))));

        var rest = string.Join('\n', lines) + "\n" + string.Join('\n', evidence) + "\n";
        var list = changes is null ? NotRecorded : ChangeList(changes, CommentText.MaxBytes - Encoding.UTF8.GetByteCount(rest) - 1);
        return string.Join('\n', lines) + "\n" + list + "\n" + string.Join('\n', evidence) + "\n";
    }

    private static string ChangeList(ChangeSet changes, int budget)
    {
        var all = changes.Files.Select(Describe).ToList();
        var everything = string.Join('\n', all);
        var overhead = Encoding.UTF8.GetByteCount(CommentText.Fenced(everything)) - Encoding.UTF8.GetByteCount(everything);
        var marker = MoreFiles(all.Count);
        var room = budget - overhead - Encoding.UTF8.GetByteCount(marker) - 1;

        var kept = new List<string>();
        var used = 0;
        foreach (var line in all)
        {
            var size = Encoding.UTF8.GetByteCount(line) + (kept.Count == 0 ? 0 : 1);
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
            ChangeKind.Deleted => 'D',
            ChangeKind.Renamed => 'R',
            _ => 'M',
        };

        var counts = file.Binary
            ? "(binary)"
            : string.Create(CultureInfo.InvariantCulture, $"(+{file.AddedLines.Count} -{file.RemovedLines.Count})");
        return file.OldPath is { } old && file.Kind == ChangeKind.Renamed ? $"{letter} {file.Path} {counts} from {old}" : $"{letter} {file.Path} {counts}";
    }

    private static string Row(string field, string cell) => $"| {Cell(field)} | {cell} |";

    private static string Cell(string text) => text.Replace("|", "\\|").Replace('\r', ' ').Replace('\n', ' ');

    private static string QuotedCell(string text) =>
        CommentText.InlineCode(text.Replace('|', PipeLookalike).Replace('\r', ' ').Replace('\n', ' '));

    private static string WithState(TreeVersion tree) =>
        tree.Sha + (tree.State == WorkingTreeState.Dirty ? " (dirty)" : "");
}
