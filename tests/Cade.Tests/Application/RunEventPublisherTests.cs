using System.Text;
using System.Text.RegularExpressions;
using Cade.Application.Ports;
using Cade.Application.Runs.Events;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Application;

public sealed class RunEventPublisherTests
{
    // Joined here, so no file holds it as one string that a secret scan matches.
    private static readonly string Token = string.Concat("ghp_", "0123456789abcdefghijklmnopqrstuvwxyz");

    [Fact]
    public void A_secret_is_gone_before_the_cut()
    {
        var port = new RecordingRunEvents();
        var publisher = PublisherTo(port, text => text.Replace(Token, "***", StringComparison.Ordinal));

        // The marker of a cut takes its bytes from the limit, so only a token that ends close behind the limit shows a cut
        // that ran before the redaction. The second and the fourth event are such tokens.
        publisher.Publish(new AgentSaid(new string('x', 4090) + Token));
        publisher.Publish(new AgentSaid(new string('x', 4060) + Token));
        publisher.Publish(new ToolCalled(Token, "toolu_1", null));
        publisher.Publish(new ToolCalled(new string('x', 95) + Token, "toolu_2", null));

        var published = port.Published
            .Select(runEvent => runEvent.Content switch
            {
                RunEventContent.Said said => said.Text,
                RunEventContent.ToolCall call => call.Tool,
                _ => throw new InvalidOperationException($"Unexpected content {runEvent.Content.GetType().Name}."),
            })
            .ToList();
        Assert.Equal(4, published.Count);
        foreach (var text in published)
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
        var redactions = 0;
        var port = new RecordingRunEvents(
            runEvent => failing == "port" && runEvent.Content is RunEventContent.Said { Text: "second" });
        var publisher = PublisherTo(port, text =>
        {
            redactions++;
            return failing == "redaction" && text == "second" ? throw new RegexMatchTimeoutException() : text;
        });

        publisher.Publish(new AgentSaid("first"));
        publisher.Publish(new AgentSaid("second"));
        publisher.Publish(new AgentSaid("third"));
        publisher.Finished(RunOutcome.Committed, TimeSpan.FromSeconds(1), turns: null, costUsd: null);

        int[] kept = failing == "port" ? [1, 3, 4] : [1, 4];
        Assert.Equal(kept, port.Published.Select(runEvent => runEvent.Sequence));
        Assert.Equal(failing == "port" ? 3 : 2, redactions);
    }

    private static RunEventPublisher PublisherTo(IRunEvents port, Func<string, string> redact) =>
        new(port, RunId.Parse("t1-20261210080910"), redact, TimeProvider.System, NullLogger.Instance);
}
