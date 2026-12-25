using System.Globalization;
using System.Text;
using Cade.Adapters.Kafka;
using Cade.Application.Runs.Events;
using Cade.Domain.Jobs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Kafka;

public sealed class RunEventCodecTests
{
    private const string TraceParent = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
    private const string TaskRun = "fix-readme-20261224101500";
    private const string SweepRun = "playground-sweep-20261224-20261224010003-sweep-1";
    private const string Model = "claude-sonnet-5-6";

    [Fact]
    public void Every_content_survives_the_wire()
    {
        var lines = new (string Line, RunEvent Event)[]
        {
            (
                """{"v":1,"type":"run-started","run":"fix-readme-20261224101500","seq":1,"at":"2026-12-24T10:15:00.120+00:00","kind":"implement","model":"claude-sonnet-5-6","task":"fix-readme","attempt":1}""",
                Event(TaskRun, 1, "2026-12-24T10:15:00.120+00:00", new RunEventContent.TaskRunStarted(
                    Kind: RunKind.Implement, Model: Model, Task: TaskId.Parse("fix-readme"), Attempt: 1))
            ),
            (
                """{"v":1,"type":"run-started","run":"playground-sweep-20261224-20261224010003-sweep-1","seq":1,"at":"2026-12-24T01:00:03.000+00:00","kind":"sweep","model":"claude-sonnet-5-6","job":17}""",
                Event(SweepRun, 1, "2026-12-24T01:00:03.000+00:00", new RunEventContent.JobRunStarted(
                    RunKind.Sweep, Model, new JobKey(17)))
            ),
            (
                """{"v":1,"type":"agent-said","run":"fix-readme-20261224101500","seq":2,"at":"2026-12-24T10:15:04.000+00:00","text":"I read the readme first."}""",
                Event(TaskRun, 2, "2026-12-24T10:15:04.000+00:00", new RunEventContent.Said("I read the readme first."))
            ),
            (
                """{"v":1,"type":"tool-called","run":"fix-readme-20261224101500","seq":3,"at":"2026-12-24T10:15:09.000+00:00","call":"toolu_01","tool":"Bash","detail":"dotnet test"}""",
                Event(TaskRun, 3, "2026-12-24T10:15:09.000+00:00", new RunEventContent.ToolCall(
                    CallId: "toolu_01", Tool: "Bash", Detail: "dotnet test"))
            ),
            (
                """{"v":1,"type":"tool-returned","run":"fix-readme-20261224101500","seq":4,"at":"2026-12-24T10:15:14.000+00:00","call":"toolu_01","failed":false}""",
                Event(TaskRun, 4, "2026-12-24T10:15:14.000+00:00", new RunEventContent.ToolReturn("toolu_01", IsError: false))
            ),
            (
                """{"v":1,"type":"run-finished","run":"fix-readme-20261224101500","seq":5,"at":"2026-12-24T10:15:41.000+00:00","outcome":"committed","durationMs":41000,"turns":7,"costUsd":0.42}""",
                Event(TaskRun, 5, "2026-12-24T10:15:41.000+00:00", new RunEventContent.Finished(
                    RunOutcome.Committed, TimeSpan.FromSeconds(41), Turns: 7, CostUsd: 0.42m))
            ),
            (
                """{"v":1,"type":"run-finished","run":"fix-readme-20261224101500","seq":6,"at":"2026-12-24T10:15:42.000+00:00","outcome":"timed_out","durationMs":42000}""",
                Event(TaskRun, 6, "2026-12-24T10:15:42.000+00:00", new RunEventContent.Finished(
                    RunOutcome.TimedOut, TimeSpan.FromSeconds(42), Turns: null, CostUsd: null))
            ),
        };

        foreach (var (line, expected) in lines)
        {
            var written = RunEventCodec.Write(expected);

            Assert.Equal(line, Encoding.UTF8.GetString(written));
            Assert.True(RunEventCodec.TryRead(written, expected.TraceParent, out var readBack));
            Assert.Equal(expected, readBack);
            Assert.True(RunEventCodec.TryRead(Encoding.UTF8.GetBytes(line), TraceParent, out var shown));
            Assert.Equal(expected, shown);
        }
    }

    [Theory]
    [InlineData("""{"v":2,"type":"agent-said","run":"a-20261224101500","seq":1,"at":"2026-12-24T10:15:00+00:00","text":"x"}""")]
    [InlineData("""{"v":1,"type":"agent-thought","run":"a-20261224101500","seq":1,"at":"2026-12-24T10:15:00+00:00"}""")]
    [InlineData("""{"v":1,"type":"run-finished","run":"a-20261224101500","seq":1,"at":"2026-12-24T10:15:00+00:00","outcome":"vanished","durationMs":1}""")]
    [InlineData("not json")]
    [InlineData("""{"v":1,"type":"agent-said","run":"a","seq":1,"at":"2026-12-24T10:15:00+00:00","text":"x"}""")]
    [InlineData("""{"v":1,"type":"run-finished","run":"a-20261224101500","seq":1,"at":"2026-12-24T10:15:00+00:00","outcome":"committed","durationMs":9223372036854775807}""")]
    [InlineData("""{"v":1,"type":"agent-said","run":"a-20261224101500","seq":1,"at":"2026-12-24T10:15:00+00:00","text":"\ud800"}""")]
    public void A_reader_skips_what_it_does_not_know(string value)
    {
        Assert.False(RunEventCodec.TryRead(Encoding.UTF8.GetBytes(value), traceParent: null, out _));
    }

    private static RunEvent Event(string run, int sequence, string at, RunEventContent content) => new(
        Run: RunId.Parse(run),
        Sequence: sequence,
        At: DateTimeOffset.Parse(at, CultureInfo.InvariantCulture),
        TraceParent: TraceParent,
        Content: content);
}
