using Cade.Adapters.ClaudeCode.StreamJson;
using Cade.Application.Agents;
using Cade.Domain.Agents;
using Cade.Domain.Reviews;

namespace Cade.Tests.Adapters.ClaudeCode.StreamJson;

public sealed class RecordedRunTests
{
    [Fact]
    public void Real_transcript_yields_one_session_and_one_success()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Adapters", "ClaudeCode", "Recordings", "first-real-run.jsonl");

        var events = File.ReadLines(path).SelectMany(line => StreamJsonParser.Parse(line, null)).ToList();

        var session = Assert.Single(events.OfType<SessionStarted>());
        Assert.StartsWith("claude-sonnet-5-5", session.Model);
        var finished = Assert.Single(events.OfType<SessionFinished>());
        Assert.Equal("success", finished.Subtype);
        Assert.NotEmpty(events.OfType<ToolCalled>());
    }

    [Fact]
    public void Recorded_review_run_returns_its_verdict()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Adapters", "ClaudeCode", "Recordings", "review-verdict.jsonl");
        var accumulator = new AgentEventAccumulator();

        foreach (var line in File.ReadLines(path))
        {
            accumulator.AddRange(StreamJsonParser.Parse(line, AnswerKind.Verdict));
        }

        var telemetry = accumulator.ToTelemetry(0, Termination.Exited);
        Assert.True(telemetry.FinishedCleanly);
        var verdict = Assert.IsType<ReviewVerdict>(telemetry.Verdict);
        Assert.Equal(ReviewApproval.Approve, verdict.Approval);
        Assert.Equal(["fixture"], verdict.Reasons);
        Assert.Equal(MergeRecommendation.MergeAsIs, verdict.Recommendation);
        Assert.Empty(verdict.Findings);
    }
}
