using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain.Runs;

public sealed class RunIdTests
{
    [Fact]
    public void Run_id_is_task_id_and_utc_timestamp()
    {
        var startedAt = new DateTimeOffset(2026, 12, 10, 10, 9, 10, TimeSpan.FromHours(2));

        Assert.Equal("t1-20261210080910", RunId.For(TaskId.Parse("t1"), startedAt).Value);
    }

    [Fact]
    public void Verifier_run_id_carries_its_sequence()
    {
        var startedAt = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal("t1-20261212120000-verify-2", RunId.For(TaskId.Parse("t1"), startedAt, RunRole.Verifier, 2).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => RunId.For(TaskId.Parse("t1"), startedAt, RunRole.Verifier, 0));
    }

    [Fact]
    public void Implement_run_id_keeps_its_format()
    {
        var startedAt = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal("t1-20261212120000", RunId.For(TaskId.Parse("t1"), startedAt, RunRole.Implement, 1).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => RunId.For(TaskId.Parse("t1"), startedAt, RunRole.Implement, 2));
    }

    [Fact]
    public void Review_and_fix_run_ids_carry_kind_and_sequence()
    {
        var startedAt = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal("t1-20261212120000-review-1", RunId.For(TaskId.Parse("t1"), startedAt, RunRole.Review, 1).Value);
        Assert.Equal("t1-20261212120000-fix-2", RunId.For(TaskId.Parse("t1"), startedAt, RunRole.Fix, 2).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => RunId.For(TaskId.Parse("t1"), startedAt, RunRole.Review, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunId.For(TaskId.Parse("t1"), startedAt, RunRole.Fix, -1));
    }

    [Fact]
    public void Runs_of_one_attempt_differ_under_a_fixed_clock()
    {
        var task = TaskId.Parse("t1");
        var at = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

        var ids = new[]
        {
            RunId.For(task, at, RunRole.Implement, 1),
            RunId.For(task, at, RunRole.Verifier, 1),
            RunId.For(task, at, RunRole.Review, 1),
            RunId.For(task, at, RunRole.Fix, 1),
            RunId.For(task, at, RunRole.Verifier, 2),
            RunId.For(task, at, RunRole.Review, 2),
            RunId.For(task, at, RunRole.Fix, 2),
        };

        Assert.Equal(7, ids.Select(id => id.Value).Distinct().Count());
    }

    [Theory]
    [InlineData("t1-20261212120000")]
    [InlineData("t1-20261212120000-review-1")]
    [InlineData("t1-20261212120000-verify-2")]
    [InlineData("t1-20261212120000-plan-1")]
    [InlineData("t1-20261212120000-sweep-1")]
    [InlineData("t1-20261212120000-triage-1")]
    public void Parse_reads_a_run_id_back(string value)
    {
        Assert.Equal(value, RunId.Parse(value).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("T1-20261212120000")]
    [InlineData("t1 20261212120000")]
    [InlineData("t1-`20261212120000`")]
    public void Parse_refuses_text_that_is_not_a_run_id(string value)
    {
        Assert.Throws<InvalidInputException>(() => RunId.Parse(value));
    }

    [Theory]
    [InlineData("t1-20261216120000", true)]
    [InlineData("t1-20261216120000-review-1", true)]
    [InlineData("t1-20261216120000-fix-2", true)]
    [InlineData("t1-20261216120000-verify-10", true)]
    [InlineData("add-review-2-20261216120000", true)]
    [InlineData("foo", false)]
    [InlineData("task-2026", false)]
    [InlineData("task-20261216120000-review", false)]
    [InlineData("task-20261216120000-verify-0", false)]
    [InlineData("task-20261216120000-fix-01", false)]
    public void Run_id_grammar(string value, bool accepted)
    {
        if (accepted)
        {
            Assert.Equal(value, RunId.Parse(value).Value);
            return;
        }

        var error = Assert.Throws<InvalidInputException>(() => RunId.Parse(value));
        Assert.StartsWith($"Run id '{value}' is invalid, it must be <task id>-<yyyyMMddHHmmss>", error.Message);
    }

    [Fact]
    public void RunId_rejects_a_sequence_with_a_leading_zero()
    {
        var error = Assert.Throws<InvalidInputException>(() => RunId.Parse("t1-20261216120000-fix-01"));

        Assert.Equal(
            "Run id 't1-20261216120000-fix-01' is invalid, it must be <task id>-<yyyyMMddHHmmss>, optionally followed by " +
            "-review-<n>, -fix-<n>, -verify-<n>, -plan-<n>, -sweep-<n> or -triage-<n> with n at least 1 and without a " +
            "leading zero.",
            error.Message);
    }
}
