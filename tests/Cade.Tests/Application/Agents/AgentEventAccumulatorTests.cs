using Cade.Application.Agents;
using Cade.Domain.Agents;
using Cade.Domain.Reviews;

namespace Cade.Tests.Application.Agents;

public sealed class AgentEventAccumulatorTests
{
    [Fact]
    public void First_session_wins_last_result_wins_and_tools_are_counted()
    {
        var firstSession = new SessionStarted("s1", "model-a", "2.1.340");
        var firstResult = new SessionFinished("s1", "error_max_turns", true, 3, 0.1m, 100, null);
        var lastResult = new SessionFinished("s1", "success", false, 5, 0.2m, 200, null);
        var accumulator = new AgentEventAccumulator();

        var bash = new ToolCalled(ToolName: "Bash", CallId: null, Detail: null);
        var edit = new ToolCalled(ToolName: "Edit", CallId: null, Detail: null);
        accumulator.AddRange([firstSession, bash, firstResult]);
        accumulator.AddRange([new SessionStarted("s2", "model-b", null), edit, lastResult]);
        var telemetry = accumulator.ToTelemetry(0, Termination.Exited);

        Assert.Same(firstSession, telemetry.Session);
        Assert.Same(lastResult, telemetry.Finished);
        Assert.Equal(2, telemetry.ToolCalls);
        Assert.Equal(0, telemetry.ExitCode);
        Assert.Equal(Termination.Exited, telemetry.Termination);
    }

    [Fact]
    public void Verdict_reaches_the_telemetry()
    {
        var verdict = ReviewVerdict.Create(ReviewApproval.Approve, [], MergeRecommendation.MergeAsIs, []);
        var accumulator = new AgentEventAccumulator();

        accumulator.AddRange([new AnswerReturned(verdict)]);

        Assert.Same(verdict, accumulator.ToTelemetry(0, Termination.Exited).Verdict);
    }

    [Fact]
    public void Later_verdict_replaces_an_earlier_one()
    {
        var first = ReviewVerdict.Create(ReviewApproval.Approve, [], MergeRecommendation.MergeAsIs, []);
        var last = ReviewVerdict.Create(ReviewApproval.RequestChanges, ["Fix it"], MergeRecommendation.NeedsOwner, []);
        var accumulator = new AgentEventAccumulator();

        accumulator.AddRange([new AnswerReturned(first)]);
        accumulator.AddRange([new AnswerReturned(last)]);

        Assert.Same(last, accumulator.ToTelemetry(0, Termination.Exited).Verdict);
        Assert.Null(new AgentEventAccumulator().ToTelemetry(0, Termination.Exited).Verdict);
    }
}
