using System.Globalization;
using Cade.Domain.Tasks;
using Cade.Worker.Runs;

namespace Cade.Tests.Runs;

public sealed class PullRequestBodyTests
{
    private static readonly TaskSpec Task = new(
        TaskId.Parse("t1"), TaskTitle.Parse("Fix the login page"), "# Fix the login page\n\n## Goal\nDo it.\n");

    [Fact]
    public void Body_has_task_text_and_run_table()
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
        try
        {
            var body = PullRequestBody.Build(Task, RunRecordStoreTests.Sample());

            Assert.StartsWith(Task.Body.TrimEnd(), body);
            Assert.Contains("\n---\n", body);
            Assert.Contains("| Field | Value |", body);
            Assert.Contains("| Run | t1-20261210080910 |", body);
            Assert.Contains("| Base commit | b1 |", body);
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
        var record = RunRecordStoreTests.Sample() with { TotalCostUsd = null };

        var body = PullRequestBody.Build(Task, record);

        Assert.Contains("| Cost (USD, estimate) | not reported |", body);
    }
}
