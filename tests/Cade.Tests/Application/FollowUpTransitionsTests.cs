using Cade.Application.Runs;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

public sealed class FollowUpTransitionsTests
{
    private const string SaveFailure = "could not save the run record: disk full";
    private const string Label = "fix round 1";

    public static TheoryData<RunOutcome, bool, TaskState?, string?, int> Rows => new()
    {
        { RunOutcome.AgentFailed, false, TaskState.NeedsHuman, SaveFailure, 0 },
        { RunOutcome.Committed, true, null, null, 0 },
        { RunOutcome.Reviewed, true, null, null, 0 },
        { RunOutcome.NoChanges, true, TaskState.NeedsHuman, "fix round 1 made no changes", 0 },
        { RunOutcome.AgentFailed, true, TaskState.NeedsHuman, "fix round 1 failed (error_during_execution)", 0 },
        { RunOutcome.TimedOut, true, TaskState.NeedsHuman, "fix round 1 timed out", 0 },
        { RunOutcome.SecretDetected, true, TaskState.NeedsHuman, "secret found in commit: CLAUDE_CODE_OAUTH_TOKEN", 0 },
        { RunOutcome.OrchestratorError, true, TaskState.NeedsHuman, "orchestrator error in fix round 1: mirror fetch failed", 0 },
        { RunOutcome.Cancelled, true, TaskState.Queued, "attempt cancelled", 0 },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Report_maps_to_the_next_state(
        RunOutcome outcome, bool recordSaved, TaskState? next, string? reason, int delaySeconds)
    {
        _ = FollowUpTransitions.TryFail(ReportOf(outcome, recordSaved), Label, out var result);

        if (next is null)
        {
            Assert.Null(result);
            return;
        }

        Assert.NotNull(result);
        var shape = Shape(result);
        Assert.Equal(next, shape.Next);
        Assert.Equal(reason, shape.Reason);
        Assert.Equal(TimeSpan.FromSeconds(delaySeconds), shape.Delay);
    }

    [Fact]
    public void Cancelled_run_returns_the_cancelled_result()
    {
        _ = FollowUpTransitions.TryFail(ReportOf(RunOutcome.Cancelled, recordSaved: true), "review 2", out var result);

        Assert.IsType<StageResult.Cancelled>(result);
    }

    [Fact]
    public void Failed_review_names_its_first_error()
    {
        var report = SampleRun.Report(RunOutcome.AgentFailed, SampleRun.Agent(), true, "the reviewer returned no verdict");

        _ = FollowUpTransitions.TryFail(report, "review 1", out var result);

        Assert.Equal("review 1 failed (the reviewer returned no verdict)", (result as StageResult.Transition)?.Reason);
    }

    [Fact]
    public void Failed_run_without_an_error_or_a_result_names_its_exit_code()
    {
        var agent = SampleRun.Agent() with { Finished = null, ExitCode = 137 };

        _ = FollowUpTransitions.TryFail(SampleRun.Report(RunOutcome.AgentFailed, agent), Label, out var result);

        Assert.Equal("fix round 1 failed (exit 137)", (result as StageResult.Transition)?.Reason);
    }

    [Fact]
    public void Saved_record_continues()
    {
        var report = SampleRun.Report(
            RunOutcome.Committed, SampleRun.Agent(), recordSaved: true, "could not delete the git directory: busy");

        Assert.False(FollowUpTransitions.TryFail(report, Label, out var result));
        Assert.Null(result);
    }

    private static RunReport ReportOf(RunOutcome outcome, bool recordSaved)
    {
        var errors = new List<string>();
        if (outcome == RunOutcome.SecretDetected)
        {
            errors.Add("secret found in commit: CLAUDE_CODE_OAUTH_TOKEN");
        }

        if (outcome == RunOutcome.OrchestratorError)
        {
            errors.Add("mirror fetch failed");
        }

        if (!recordSaved)
        {
            errors.Add(SaveFailure);
        }

        var agent = SampleRun.Agent();
        if (outcome == RunOutcome.AgentFailed)
        {
            agent = agent with { Finished = agent.Finished! with { Subtype = "error_during_execution", IsError = true } };
        }

        return SampleRun.Report(outcome, agent, recordSaved, [.. errors]);
    }

    // A requeue goes to queued, and only a requeue has a delay.
    private static (TaskState Next, string? Reason, TimeSpan Delay) Shape(StageResult result) => result switch
    {
        StageResult.Transition transition => (transition.Next, transition.Reason, TimeSpan.Zero),
        StageResult.Requeue requeue => (TaskState.Queued, requeue.Reason, requeue.Delay),
        _ => throw new InvalidOperationException($"Unknown stage result {result.GetType().Name}."),
    };
}
