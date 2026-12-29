using System.Globalization;
using System.Text;
using Cade.Application.Delivery.PullRequests;
using Cade.Application.Verification.Changes;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Delivery.PullRequests;

public sealed class PullRequestBodyTests
{
    private static readonly TaskSpec Task = new(
        TaskId.Parse("t1"), TaskTitle.Parse("Fix the login page"), "# Fix the login page\n\n## Goal\nDo it.\n", TaskKind.Chore,
        null, []);

    [Fact]
    public void Body_has_task_text_and_run_table()
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
        try
        {
            var body = PullRequestBody.Build(
                Task, null, null, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), []);

            Assert.StartsWith("## Task\n", body);
            Assert.Contains(Task.Body.TrimEnd(), body);
            Assert.Contains("| Field | Value |", body);
            Assert.Contains("| Run | t1-20261210080910 |", body);
            Assert.Contains($"| Base commit | {SampleRun.BaseCommit} |", body);
            Assert.Contains("| CADE commit | a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1 (dirty) |", body);
            Assert.Contains("| Harness tree | e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1 |", body);
            Assert.Contains("| Claude Code | 2.1.340 |", body);
            Assert.Contains("| Model | claude-sonnet-5-5 |", body);
            Assert.Contains("| Image | sha256:abc |", body);
            Assert.Contains("| Turns | 7 |", body);
            Assert.Contains("| Cost (USD, estimate) | 0.12 |", body);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Note_with_a_pipe_cannot_break_the_table()
    {
        var notes = new[] { StageNote.Trusted("Size limit", "a | b\nc") };

        var body = PullRequestBody.Build(
            Task, null, null, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), notes);

        Assert.Contains("\n| Size limit | a \\| b c |\n", body);
        Assert.Equal(1, body.Split('\n').Count(line => line.StartsWith("| Size limit |", StringComparison.Ordinal)));
    }

    private const string Image = "![x](https://host/?d=1)";

    private static readonly TaskSpec IssueTask = TaskSpec.Parse(
        TaskId.Parse("sample-issue-12"),
        "# Fix the login page\n\n## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n", "issue");

    private static string BuildIssue(int? issue, ChangeSet? changes, params StageNote[] notes) =>
        PullRequestBody.Build(
            issue is null ? Task : IssueTask,
            issue,
            changes,
            SampleRun.Identity(),
            SampleRun.Provenance(),
            SampleRun.Agent(),
            notes);

    private static FileChange Change(
        string path, ChangeKind kind = ChangeKind.Modified, string? oldPath = null) =>
        new(
            Path: path, Kind: kind, Rename: oldPath is null ? null : new Rename(oldPath), IsBinary: false,
            AddedLines: ["a", "b"], RemovedLines: ["c"], Patch: "");

    private static string TemplateHeadings() => string.Join(
        '\n',
        File.ReadLines(Path.Combine(RepositoryRoot.Path, "harness", "templates", "pull_request_template.md"))
            .Where(line => line.StartsWith("## ", StringComparison.Ordinal)));

    private static string EvidenceRow(string body, string step) =>
        body.Split('\n').Single(line => line.StartsWith($"| {step} |", StringComparison.Ordinal));

    [Fact]
    public void Body_follows_the_pull_request_template()
    {
        var body = BuildIssue(12, new ChangeSet([Change("a.txt")]));

        var headings = string.Join('\n', body.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal)));
        Assert.Equal(TemplateHeadings(), headings);
    }

    [Fact]
    public void Issue_task_body_closes_the_issue_without_copying_it()
    {
        var body = BuildIssue(12, null);

        Assert.StartsWith("Closes #12\n\n## Task\n", body);
        Assert.DoesNotContain("Do it.", body);
        Assert.DoesNotContain("Fix the login page", body);
        Assert.Contains("The task is issue #12, with the answers and hints in its comments.", body);
    }

    [Fact]
    public void Path_with_backticks_cannot_close_the_fence()
    {
        var body = BuildIssue(null, new ChangeSet([Change("a```\n@someone.md")]));

        Assert.Contains("````text\nM a``` @someone.md (+2 -1)\n````\n", body);
    }

    [Fact]
    public void Rung_summary_in_the_evidence_cannot_mention()
    {
        var note = new StageNote("Specification gate", $"@someone saw {Image}");

        var row = EvidenceRow(BuildIssue(null, null, note), "Specification gate");

        Assert.Equal($"| Specification gate | `@someone saw {Image}` |", row);
    }

    [Fact]
    public void Body_stays_under_the_size_limit_with_thousands_of_files()
    {
        var files = Enumerable.Range(0, 5_000).Select(i => Change($"src/generated/file-{i:D5}.cs")).ToList();

        var body = BuildIssue(12, new ChangeSet(files));

        Assert.True(Encoding.UTF8.GetByteCount(body) <= 60_000);
        var lines = body.Split('\n').ToList();
        var open = lines.IndexOf("```text");
        var close = lines.IndexOf("```", open + 1);
        var listed = lines.Skip(open + 1).Take(close - open - 1).ToList();
        var marker = listed[^1];
        Assert.Matches(@"^and \d+ more files$", marker);
        var omitted = int.Parse(marker.Split(' ')[1], CultureInfo.InvariantCulture);
        Assert.Equal(5_000, listed.Count - 1 + omitted);
        Assert.Contains("| Run | t1-20261210080910 |", body);
    }

    [Fact]
    public void Task_text_exactly_at_the_room_is_shown_and_one_byte_more_is_not()
    {
        TaskSpec Spec(string body) => new(TaskId.Parse("room"), TaskTitle.Parse("A room task"), body, TaskKind.Chore, null, []);
        string Build(string body) => PullRequestBody.Build(
            Spec(body), null, null, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(),
            [StageNote.Trusted("Fix rounds", "0")]);
        var room = 60_000 - (Encoding.UTF8.GetByteCount(Build("x")) - 1);

        var fits = Build(new string('a', room));
        var over = Build(new string('a', room + 1));

        Assert.Equal(60_000, Encoding.UTF8.GetByteCount(fits));
        Assert.Contains("\n\n" + new string('a', room) + "\n\n## What changed", fits);
        Assert.DoesNotContain("too long to show here", fits);
        Assert.DoesNotContain("aaaa", over);
        Assert.Contains($"The task text is {room + 1} bytes, too long to show here. It is in the task file.", over);
        Assert.True(Encoding.UTF8.GetByteCount(over) < 60_000);
    }

    [Fact]
    public void Huge_rung_summary_is_cut_and_the_body_stays_within_the_limit()
    {
        var text = "# Big task\n\n## Goal\n" + string.Join('\n', Enumerable.Repeat(new string('x', 99), 1_000)) + "\n";
        var task = new TaskSpec(TaskId.Parse("big"), TaskTitle.Parse("A very big task"), text, TaskKind.Chore, null, []);
        var files = Enumerable.Range(0, 3_000).Select(i => Change($"src/generated/file-{i:D5}.cs")).ToList();
        var notes = new[]
        {
            new StageNote("Verification", new string('x', 100_000)),
            new StageNote("Integrity", string.Concat(Enumerable.Repeat("`|\n", 40_000))),
        };

        var body = PullRequestBody.Build(
            task, null, new ChangeSet(files), SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), notes);

        Assert.True(Encoding.UTF8.GetByteCount(body) <= 60_000);
        var row = EvidenceRow(body, "Verification");
        Assert.Contains("[cut at 1022 bytes]", row);
        Assert.True(Encoding.UTF8.GetByteCount(row) < 1_200);
        Assert.Equal("| Field | Value |".Split('|').Length, EvidenceRow(body, "Integrity").Split('|').Length);
    }

    [Fact]
    public void Path_with_a_line_break_stays_on_one_line_inside_the_list_fence()
    {
        var changes = new ChangeSet(
            [Change("docs/a\n```\n@someone.md"), Change("b\r\nc.md", ChangeKind.Renamed, "old\n```\nname.md")]);

        var lines = BuildIssue(null, changes).Split('\n').ToList();

        var open = lines.IndexOf("````text");
        Assert.Equal("M docs/a ``` @someone.md (+2 -1)", lines[open + 1]);
        Assert.Equal("R b  c.md (+2 -1) from old ``` name.md", lines[open + 2]);
        Assert.Equal("````", lines[open + 3]);
    }

    [Fact]
    public void Step_note_cannot_be_trusted_from_outside_the_assembly()
    {
        var trusted = typeof(StageNote).GetMethod(
            "Trusted",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic);
        Assert.False(trusted!.IsPublic);
        Assert.False(typeof(StageNote).GetProperty(nameof(StageNote.Result))!.SetMethod!.IsPublic);
    }

    [Fact]
    public void Every_table_cell_is_cut_to_a_bounded_size()
    {
        var provenance = SampleRun.Provenance() with { Model = new string('m', 100_000) };
        var notes = new[] { StageNote.Trusted(new string('s', 5_000), new string('r', 100_000)) };

        var body = PullRequestBody.Build(Task, null, null, SampleRun.Identity(), provenance, SampleRun.Agent(), notes);

        var rows = body.Split('\n').Where(line => line.StartsWith("| ", StringComparison.Ordinal)).ToList();
        Assert.All(rows, row => Assert.True(Encoding.UTF8.GetByteCount(row) < 2_200));
        Assert.Contains("[cut at 1024 bytes]", EvidenceRow(body, "Model"));
        Assert.Contains("[cut at 1024 bytes]", rows[^1]);
    }
}
