using System.Text;
using System.Text.RegularExpressions;
using Cade.Application.Ports;
using Cade.Application.Runs.Events;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Application;

public sealed class RunEventPublisherTests
{
    private static readonly string Token = ScriptedSandboxRuntime.MadeUpToken;

    /// <summary>
    /// The marker of a cut takes its bytes from the limit.
    /// A cut that ran before the redaction therefore shows only at a token that ends close behind the limit.
    /// Such tokens end the second <see cref="AgentSaid"/>, the name of the second <see cref="ToolCalled"/> and the last call.
    /// </summary>
    [Fact]
    public void A_secret_is_gone_before_the_cut()
    {
        var port = new RecordingRunEvents();
        var publisher = PublisherTo(
            port, text => text.Replace(Token, "***", StringComparison.Ordinal), new CapturingLogger<RunEventPublisher>());

        publisher.Publish(new AgentSaid(new string('x', 4090) + Token));
        publisher.Publish(new AgentSaid(new string('x', 4060) + Token));
        publisher.Publish(new ToolCalled(Token, "toolu_1", null));
        publisher.Publish(new ToolCalled(new string('x', 95) + Token, "toolu_2", null));
        publisher.Publish(new ToolCalled("Bash", new string('x', 95) + Token, new string('x', 4060) + Token));

        Assert.Equal(5, port.Published.Count);
        foreach (var text in port.Published.SelectMany(runEvent => StringsOf(runEvent.Content)))
        {
            Assert.True(Encoding.UTF8.GetByteCount(text) <= 4096);
            for (var start = 0; start + 8 <= Token.Length; start++)
            {
                Assert.DoesNotContain(Token.Substring(start, 8), text, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData("redaction")]
    [InlineData("port")]
    public void A_failure_drops_the_event_and_keeps_its_number(string failing)
    {
        const string TimeoutMessage = "The pattern gave up.";
        var redactions = 0;
        var logger = new CapturingLogger<RunEventPublisher>();
        var port = new RecordingRunEvents(
            runEvent => failing == "port" && runEvent.Content is RunEventContent.Said { Text: "second" });
        var publisher = PublisherTo(
            port,
            text =>
            {
                redactions++;
                return failing == "redaction" && text == "second"
                    ? throw new RegexMatchTimeoutException(TimeoutMessage)
                    : text;
            },
            logger);

        publisher.Publish(new AgentSaid("first"));
        publisher.Publish(new AgentSaid("second"));
        publisher.Publish(new AgentSaid("third"));
        publisher.Finished(RunOutcome.Committed, TimeSpan.FromSeconds(1), turns: null, costUsd: null);

        int[] kept = failing == "port" ? [1, 3, 4] : [1, 4];
        Assert.Equal(kept, port.Published.Select(runEvent => runEvent.Sequence));
        Assert.Equal(failing == "port" ? 3 : 2, redactions);
        var entry = Assert.Single(logger.Entries);
        string[] withheld = ["first", "second", "third", RecordingRunEvents.FailureMessage, TimeoutMessage];
        Assert.All(withheld, text => Assert.DoesNotContain(text, entry.Message, StringComparison.Ordinal));
    }

    private static RunEventPublisher PublisherTo(IRunEvents port, Func<string, string> redact, ILogger logger) =>
        new(port, RunId.Parse("t1-20261210080910"), redact, TimeProvider.System, logger);

    private static string[] StringsOf(RunEventContent content) => content switch
    {
        RunEventContent.Said said => [said.Text],
        RunEventContent.ToolCall call => [call.CallId, call.Tool, call.Detail],
        _ => throw new InvalidOperationException($"Unexpected content {content.GetType().Name}."),
    };
}
