using System.Globalization;
using Cade.Application.Delivery;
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
            var body = PullRequestBody.Build(Task, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), []);

            Assert.StartsWith(Task.Body.TrimEnd(), body);
            Assert.Contains("\n---\n", body);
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

        var body = PullRequestBody.Build(Task, SampleRun.Identity(), SampleRun.Provenance(), agent, []);

        Assert.Contains("| Cost (USD, estimate) | not reported |", body);
    }

    [Fact]
    public void Body_names_the_runtime()
    {
        var body = PullRequestBody.Build(Task, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), []);

        Assert.Contains("| Runtime | docker |", body);
    }

    [Fact]
    public void Body_lists_step_notes_after_the_record()
    {
        var notes = new[] { new StepNote("Verification", "not run in this version"), new StepNote("Review", "not run in this version") };

        var body = PullRequestBody.Build(Task, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), notes);

        var lines = body.Split('\n');
        var cost = Array.IndexOf(lines, "| Cost (USD, estimate) | 0.12 |");
        Assert.Equal("| Verification | not run in this version |", lines[cost + 1]);
        Assert.Equal("| Review | not run in this version |", lines[cost + 2]);
    }

    [Fact]
    public void Note_with_a_pipe_cannot_break_the_table()
    {
        var notes = new[] { new StepNote("Size limit", "a | b\nc") };

        var body = PullRequestBody.Build(Task, SampleRun.Identity(), SampleRun.Provenance(), SampleRun.Agent(), notes);

        Assert.Contains("\n| Size limit | a \\| b c |\n", body);
        Assert.Equal(1, body.Split('\n').Count(line => line.StartsWith("| Size limit |", StringComparison.Ordinal)));
    }
}
