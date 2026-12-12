using Cade.Adapters.ClaudeCode;
using Cade.Domain.Agents;

namespace Cade.Tests.Adapters.ClaudeCode;

public sealed class RecordedRunTests
{
    [Fact]
    public void Real_transcript_yields_one_session_and_one_success()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Adapters", "ClaudeCode", "Recordings", "first-real-run.jsonl");

        var events = File.ReadLines(path).SelectMany(StreamJsonParser.Parse).ToList();

        var session = Assert.Single(events.OfType<SessionStarted>());
        Assert.StartsWith("claude-sonnet-5-5", session.Model);
        var finished = Assert.Single(events.OfType<SessionFinished>());
        Assert.Equal("success", finished.Subtype);
        Assert.NotEmpty(events.OfType<ToolCalled>());
    }
}
