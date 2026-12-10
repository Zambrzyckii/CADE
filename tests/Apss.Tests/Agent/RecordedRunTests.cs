using Apss.Worker.Agent;

namespace Apss.Tests.Agent;

public sealed class RecordedRunTests
{
    [Fact]
    public void Real_transcript_yields_one_session_and_one_success()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Agent", "Recordings", "first-real-run.jsonl");

        var events = File.ReadLines(path).SelectMany(StreamJsonParser.Parse).ToList();

        var session = Assert.Single(events.OfType<SessionStarted>());
        Assert.StartsWith("claude-sonnet-5-5", session.Model);
        var finished = Assert.Single(events.OfType<RunFinished>());
        Assert.Equal("success", finished.Subtype);
        Assert.NotEmpty(events.OfType<ToolCalled>());
    }
}
