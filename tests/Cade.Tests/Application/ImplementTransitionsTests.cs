using Cade.Application.Runs;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

public sealed class ImplementTransitionsTests
{
    private const string SaveFailure = "could not save the run record: disk full";

    public static TheoryData<RunOutcome, bool, bool, TaskState, string?, int> Rows => new()
    {
        { RunOutcome.AgentFailed, true, false, TaskState.NeedsHuman, SaveFailure, 0 },
        { RunOutcome.Committed, true, true, TaskState.Verifying, null, 0 },
        { RunOutcome.NoChanges, true, true, TaskState.NeedsHuman, "agent made no changes", 0 },
        { RunOutcome.AgentFailed, true, true, TaskState.NeedsHuman, "agent failed (error_during_execution)", 0 },
        { RunOutcome.TimedOut, true, true, TaskState.NeedsHuman, "agent timed out", 0 },
        {
            RunOutcome.SecretDetected, true, true, TaskState.NeedsHuman,
            "secret found in commit: CLAUDE_CODE_OAUTH_TOKEN", 0
        },
        {
            RunOutcome.OrchestratorError, false, true, TaskState.Queued,
            "orchestrator error before the agent: mirror fetch failed", 60
        },
        { RunOutcome.OrchestratorError, true, true, TaskState.NeedsHuman, "orchestrator error: mirror fetch failed", 0 },
        { RunOutcome.Cancelled, true, true, TaskState.Queued, "attempt cancelled", 0 },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Report_maps_to_the_next_state(
        RunOutcome outcome, bool agentRan, bool recordSaved, TaskState next, string? reason, int delaySeconds)
    {
        var report = ReportOf(outcome, agentRan, recordSaved);

        var result = Shape(ImplementTransitions.For(report));

        Assert.Equal(next, result.Next);
        Assert.Equal(reason, result.Reason);
        Assert.Equal(TimeSpan.FromSeconds(delaySeconds), result.Delay);
    }

    [Fact]
    public void Failed_agent_without_a_result_names_its_exit_code()
    {
        var agent = SampleRun.Agent() with { Finished = null, ExitCode = 137 };

        var result = ImplementTransitions.For(SampleRun.Report(RunOutcome.AgentFailed, agent));

        Assert.Equal("agent failed (exit 137)", Assert.IsType<StageResult.Transition>(result).Reason);
    }

    [Fact]
    public void Unsaved_record_needs_a_human_with_the_last_error()
    {
        var report = SampleRun.Report(
            RunOutcome.Committed, SampleRun.Agent(), recordSaved: false, "mirror fetch failed", SaveFailure);

        var result = Assert.IsType<StageResult.Transition>(ImplementTransitions.For(report));

        Assert.Equal((TaskState.NeedsHuman, SaveFailure), (result.Next, result.Reason));
    }

    private static RunReport ReportOf(RunOutcome outcome, bool agentRan, bool recordSaved)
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

        return SampleRun.Report(outcome, agentRan ? agent : null, recordSaved, [.. errors]);
    }

    // A requeue goes to queued, and only a requeue has a delay.
    private static (TaskState Next, string? Reason, TimeSpan Delay) Shape(StageResult result) => result switch
    {
        StageResult.Transition transition => (transition.Next, transition.Reason, TimeSpan.Zero),
        StageResult.Requeue requeue => (TaskState.Queued, requeue.Reason, requeue.Delay),
        _ => throw new InvalidOperationException($"Unknown stage result {result.GetType().Name}."),
    };
}
