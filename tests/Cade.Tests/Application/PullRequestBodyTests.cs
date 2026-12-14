using System.Globalization;
using System.Text;
using Cade.Application.Delivery;
using Cade.Application.Verification;
using Cade.Domain.Agents;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

public sealed class PullRequestBodyTests
{
    private static readonly TaskSpec Task = new(
        TaskId.Parse("t1"), TaskTitle.Parse("Fix the login page"), "# Fix the login page\n\n## Goal\nDo it.\n", TaskKind.Chore, null, []);

    [Fact]
    public void Body_has_task_text_and_run_table()
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
        try
        {
            var body = PullRequestBody.Build(Task, null, null, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), []);

            Assert.StartsWith("## Task\n", body);
            Assert.Contains(Task.Body.TrimEnd(), body);
            Assert.Contains("| Field | Value |", body);
            Assert.Contains("| Run | t1-20261210080910 |", body);
            Assert.Contains($"| Base commit | {SampleRun.BaseCommit} |", body);
            Assert.Contains("| CADE commit | a1 (dirty) |", body);
            Assert.Contains("| Harness tree | h1 |", body);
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
    public void Missing_cost_shows_not_reported()
    {
        var agent = SampleRun.Agent() with { Finished = new SessionFinished("s1", "success", false, 7, null, 95000, null) };

        var body = PullRequestBody.Build(Task, null, null, SampleRun.Identity(), SampleRun.Provenance(), agent, []);

        Assert.Contains("| Cost (USD, estimate) | not reported |", body);
    }

    [Fact]
    public void Body_names_the_runtime()
    {
        var body = PullRequestBody.Build(Task, null, null, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), []);

        Assert.Contains("| Runtime | docker |", body);
    }

    [Fact]
    public void Body_lists_step_notes_after_the_record()
    {
        var notes = new[] { StepNote.Trusted("Verification", "not run in this version"), StepNote.Trusted("Review", "not run in this version") };

        var body = PullRequestBody.Build(Task, null, null, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), notes);

        var lines = body.Split('\n');
        var cost = Array.IndexOf(lines, "| Cost (USD, estimate) | 0.12 |");
        Assert.Equal("| Verification | not run in this version |", lines[cost + 1]);
        Assert.Equal("| Review | not run in this version |", lines[cost + 2]);
    }

    [Fact]
    public void Note_with_a_pipe_cannot_break_the_table()
    {
        var notes = new[] { StepNote.Trusted("Size limit", "a | b\nc") };

        var body = PullRequestBody.Build(Task, null, null, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), notes);

        Assert.Contains("\n| Size limit | a \\| b c |\n", body);
        Assert.Equal(1, body.Split('\n').Count(line => line.StartsWith("| Size limit |", StringComparison.Ordinal)));
    }

    private const string Image = "![x](https://host/?d=1)";

    private static readonly TaskSpec IssueTask = TaskSpec.Parse(
        TaskId.Parse("sample-issue-12"), "# Fix the login page\n\n## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n", "issue");

    private static string BuildIssue(int? issue, ChangeSet? changes, params StepNote[] notes) =>
        PullRequestBody.Build(issue is null ? Task : IssueTask, issue, changes, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), notes);

    private static FileChange Change(string path, ChangeKind kind = ChangeKind.Modified, string? oldPath = null, bool binary = false) =>
        new(path, oldPath, kind, binary, ["a", "b"], ["c"], "");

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
    public void File_task_body_keeps_the_task_text()
    {
        var body = BuildIssue(null, null);

        Assert.DoesNotContain("Closes", body);
        var task = body.IndexOf("## Task", StringComparison.Ordinal);
        var text = body.IndexOf(Task.Body.TrimEnd(), StringComparison.Ordinal);
        Assert.InRange(text, task + 1, body.IndexOf("## What changed", StringComparison.Ordinal));
    }

    [Fact]
    public void Changed_files_are_listed_inside_a_fence()
    {
        var changes = new ChangeSet(
            [
                Change("docs/@someone.md"),
                Change("new.txt", ChangeKind.Added),
                Change("img.png", ChangeKind.Added, binary: true),
                Change("moved.txt", ChangeKind.Renamed, "old.txt"),
                Change("gone.txt", ChangeKind.Deleted),
            ]);

        var lines = BuildIssue(null, changes).Split('\n').ToList();

        var open = lines.IndexOf("```text");
        Assert.Equal(
            [
                "M docs/@someone.md (+2 -1)",
                "A new.txt (+2 -1)",
                "A img.png (binary)",
                "R moved.txt (+2 -1) from old.txt",
                "D gone.txt (+2 -1)",
                "```",
            ],
            lines.Skip(open + 1).Take(6));
        Assert.Equal("## What changed", lines[open - 2]);
    }

    [Fact]
    public void Path_with_backticks_cannot_close_the_fence()
    {
        var body = BuildIssue(null, new ChangeSet([Change("a```\n@someone.md")]));

        Assert.Contains("````text\nM a``` @someone.md (+2 -1)\n````\n", body);
    }

    [Fact]
    public void Missing_change_set_is_not_recorded()
    {
        Assert.Contains("## What changed\n\nNot recorded.\n", BuildIssue(null, null));
    }

    [Fact]
    public void Body_names_the_kind()
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
        try
        {
            var body = BuildIssue(null, null);

            Assert.Contains("Kind: chore.", body);
            Assert.Equal("| Kind | chore |", body.Split('\n').Single(line => line.StartsWith("| Kind |", StringComparison.Ordinal)));
            Assert.Equal("| Field | Value |", body.Split('\n')[Array.IndexOf(body.Split('\n'), "## Evidence") + 2]);
            Assert.Equal("| Kind | chore |", body.Split('\n')[Array.IndexOf(body.Split('\n'), "## Evidence") + 4]);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Rung_summary_in_the_evidence_cannot_mention()
    {
        var note = new StepNote("Specification gate", $"@someone saw {Image}");

        var row = EvidenceRow(BuildIssue(null, null, note), "Specification gate");

        Assert.Equal($"| Specification gate | `@someone saw {Image}` |", row);
    }

    [Fact]
    public void Rung_summary_with_a_pipe_and_a_newline_stays_in_its_cell()
    {
        var cells = "| Field | Value |".Split('|').Length;
        foreach (var summary in new[] { $"a|{Image}\n", $"a\\|{Image}\r\nb" })
        {
            var note = new StepNote("Verification", summary);

            var row = EvidenceRow(BuildIssue(null, null, note), "Verification");

            Assert.Equal(cells, row.Split('|').Length);
            Assert.Contains($"`{summary.Replace('|', '\u00A6').Replace('\r', ' ').Replace('\n', ' ')}`", row);
            Assert.StartsWith("| Verification | `a", row);
            Assert.Contains(Image, row);
        }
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
    public void Plain_step_note_renders_quoted()
    {
        var body = BuildIssue(null, null, new StepNote("Check", $"@someone {Image}"));

        Assert.Equal($"| Check | `@someone {Image}` |", EvidenceRow(body, "Check"));
    }

    [Fact]
    public void Trusted_step_note_renders_plain()
    {
        var body = BuildIssue(null, null, StepNote.Trusted("Review", "approved, merge as is"));

        Assert.Equal("| Review | approved, merge as is |", EvidenceRow(body, "Review"));
    }

    [Fact]
    public void Long_task_text_is_cut_to_keep_the_body_within_the_limit()
    {
        var text = "# Big task\n\n## Goal\n" + string.Join('\n', Enumerable.Repeat(new string('x', 99), 1_000)) + "\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n";
        Assert.True(Encoding.UTF8.GetByteCount(text) > 100_000);
        var task = new TaskSpec(TaskId.Parse("big"), TaskTitle.Parse("A very big task"), text, TaskKind.Chore, null, []);
        var files = Enumerable.Range(0, 3_000).Select(i => Change($"src/generated/file-{i:D5}.cs")).ToList();

        var body = PullRequestBody.Build(
            task, null, new ChangeSet(files), SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), [StepNote.Trusted("Fix rounds", "0")]);

        Assert.True(Encoding.UTF8.GetByteCount(body) <= 60_000);
        Assert.Contains("[cut at ", body);
        Assert.Contains("## What changed", body);
        Assert.Contains("| Fix rounds | 0 |", body);
        var lines = body.Split('\n').ToList();
        var open = lines.IndexOf("```text");
        var close = lines.IndexOf("```", open + 1);
        var listed = lines.Skip(open + 1).Take(close - open - 1).ToList();
        Assert.Matches(@"^and \d+ more files$", listed[^1]);
        Assert.Equal(3_000, listed.Count - 1 + int.Parse(listed[^1].Split(' ')[1], CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Short_task_text_is_not_cut()
    {
        var body = BuildIssue(null, new ChangeSet([Change("a.txt")]));

        Assert.DoesNotContain("[cut at ", body);
        Assert.Contains(Task.Body.TrimEnd(), body);
    }

    [Fact]
    public void Huge_rung_summary_is_cut_and_the_body_stays_within_the_limit()
    {
        var text = "# Big task\n\n## Goal\n" + string.Join('\n', Enumerable.Repeat(new string('x', 99), 1_000)) + "\n";
        var task = new TaskSpec(TaskId.Parse("big"), TaskTitle.Parse("A very big task"), text, TaskKind.Chore, null, []);
        var files = Enumerable.Range(0, 3_000).Select(i => Change($"src/generated/file-{i:D5}.cs")).ToList();
        var notes = new[]
        {
            new StepNote("Verification", new string('x', 100_000)),
            new StepNote("Integrity", string.Concat(Enumerable.Repeat("`|\n", 40_000))),
        };

        var body = PullRequestBody.Build(
            task, null, new ChangeSet(files), SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), notes);

        Assert.True(Encoding.UTF8.GetByteCount(body) <= 60_000);
        var row = EvidenceRow(body, "Verification");
        Assert.Contains("[cut at 1024 bytes]", row);
        Assert.True(Encoding.UTF8.GetByteCount(row) < 1_200);
        Assert.Equal("| Field | Value |".Split('|').Length, EvidenceRow(body, "Integrity").Split('|').Length);
    }

    [Fact]
    public void Path_with_a_line_break_stays_on_one_line_inside_the_list_fence()
    {
        var changes = new ChangeSet([Change("docs/a\n```\n@someone.md"), Change("b\r\nc.md", ChangeKind.Renamed, "old\n```\nname.md")]);

        var lines = BuildIssue(null, changes).Split('\n').ToList();

        var open = lines.IndexOf("````text");
        Assert.Equal("M docs/a ``` @someone.md (+2 -1)", lines[open + 1]);
        Assert.Equal("R b  c.md (+2 -1) from old ``` name.md", lines[open + 2]);
        Assert.Equal("````", lines[open + 3]);
    }

    [Fact]
    public void Task_text_cut_inside_a_fence_gets_the_fence_closed()
    {
        var text = "# Big task\n\n## Goal\n````\n" + string.Join('\n', Enumerable.Repeat(new string('x', 99), 1_000)) + "\n";
        var task = new TaskSpec(TaskId.Parse("big"), TaskTitle.Parse("A very big task"), text, TaskKind.Chore, null, []);

        var body = PullRequestBody.Build(
            task, null, new ChangeSet([Change("a.txt")]), SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), []);

        var lines = body.Split('\n').ToList();
        var changed = lines.IndexOf("## What changed");
        Assert.Equal(string.Empty, lines[changed - 1]);
        Assert.StartsWith("[cut at ", lines[changed - 2], StringComparison.Ordinal);
        Assert.Equal("````", lines[changed - 3]);
        Assert.Equal(2, lines.Take(changed).Count(line => line == "````"));
        Assert.True(Encoding.UTF8.GetByteCount(body) <= 60_000);
    }

    [Fact]
    public void Step_note_cannot_be_trusted_from_outside_the_assembly()
    {
        var trusted = typeof(StepNote).GetMethod(
            "Trusted", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        Assert.False(trusted!.IsPublic);
        Assert.False(typeof(StepNote).GetProperty(nameof(StepNote.Result))!.SetMethod!.IsPublic);
    }

    [Fact]
    public void Every_table_cell_is_cut_to_a_bounded_size()
    {
        var provenance = SampleRun.Provenance() with { Model = new string('m', 100_000) };
        var notes = new[] { StepNote.Trusted(new string('s', 5_000), new string('r', 100_000)) };

        var body = PullRequestBody.Build(Task, null, null, SampleRun.Identity(), provenance, SampleRun.Agent(), notes);

        var rows = body.Split('\n').Where(line => line.StartsWith("| ", StringComparison.Ordinal)).ToList();
        Assert.All(rows, row => Assert.True(Encoding.UTF8.GetByteCount(row) < 2_200));
        Assert.Contains("[cut at 1024 bytes]", EvidenceRow(body, "Model"));
        Assert.Contains("[cut at 1024 bytes]", rows[^1]);
    }

    [Fact]
    public void Task_text_that_fits_is_kept_byte_for_byte()
    {
        const string text = "# T\n\n## Goal\n- ```sh\n  make\n  ```\nafter\n";
        var task = new TaskSpec(TaskId.Parse("list"), TaskTitle.Parse("A list fence task"), text, TaskKind.Chore, null, []);

        var body = PullRequestBody.Build(task, null, null, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), []);

        Assert.Contains("\n\n" + text.Trim() + "\n\n## What changed", body);
        Assert.DoesNotContain("[cut at", body);
    }

    [Fact]
    public void Task_text_cut_inside_an_indented_fence_gets_it_closed_at_the_same_indent()
    {
        var text = "# Big task\n\n## Goal\n1. Steps\n   ```sh\n" + string.Join('\n', Enumerable.Repeat("   " + new string('x', 96), 1_000)) + "\n";
        var task = new TaskSpec(TaskId.Parse("big"), TaskTitle.Parse("A very big task"), text, TaskKind.Chore, null, []);

        var body = PullRequestBody.Build(
            task, null, new ChangeSet([Change("a.txt")]), SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), []);

        var lines = body.Split('\n').ToList();
        var changed = lines.IndexOf("## What changed");
        Assert.StartsWith("[cut at ", lines[changed - 2], StringComparison.Ordinal);
        Assert.Equal("   ```", lines[changed - 3]);
    }
}
