using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Tasks;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Tests.Support;

namespace Cade.Tests.Application;

public sealed class AttemptTests
{
    private static Attempt NewAttempt() => new(new Claim(
        new QueuedTask(new TaskKey(1), SampleRun.Task(), RepositoryId.Parse("acme/widgets"), BranchName.Parse("main")),
        new Lease(new TaskKey(1), 1, "w1")));

    [Fact]
    public void Required_implement_run_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredImplement);

        Assert.Equal("The attempt has no implement run, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_latest_run_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredLatestRun);

        Assert.Equal("The attempt has no latest run, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_commit_names_the_missing_fact()
    {
        var attempt = NewAttempt();
        attempt.Implement = SampleRun.Report(RunOutcome.NoChanges, SampleRun.Agent());

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredCommit);

        Assert.Equal("The attempt has no commit, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_fix_brief_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredFixBrief);

        Assert.Equal("The attempt has no fix brief, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_verified_change_set_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredChanges);

        Assert.Equal("The attempt has no verified change set, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_own_change_set_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredOwnChanges);

        Assert.Equal("The attempt has no own change set, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_verification_report_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredVerification);

        Assert.Equal("The attempt has no verification report, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_review_verdict_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredVerdict);

        Assert.Equal("The attempt has no review verdict, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_review_run_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredReviewRun);

        Assert.Equal("The attempt has no review run, an earlier stage must record it.", error.Message);
    }

    [Fact]
    public void Required_gate_result_names_the_missing_fact()
    {
        var attempt = NewAttempt();

        var error = Assert.Throws<InvalidOperationException>(() => attempt.RequiredGate);

        Assert.Equal("The attempt has no gate result, an earlier stage must record it.", error.Message);
    }
}
