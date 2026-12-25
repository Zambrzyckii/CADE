using Cade.Application.Ports;
using Cade.Application.Telemetry;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs.Events;

/// <summary>The only code that builds a run event. One instance serves one run.</summary>
public sealed class RunEventPublisher(
    IRunEvents events, RunId run, Func<string, string> redact, TimeProvider clock, ILogger logger)
{
    public const int TextLimitBytes = 4096;

    private const int NameLimitBytes = 128;

    private int _sequence;
    private bool _redactionFailed;
    private bool _failureLogged;

    public void Started(RunKind kind, string model, RunRequest request) =>
        Send(() => request.Attempt is { } attempt
            ? new RunEventContent.TaskRunStarted(kind, model, request.Spec.Id, attempt)
            : new RunEventContent.JobRunStarted(
                kind, model, request.Job ?? throw new InvalidOperationException("The run has no attempt and no job.")));

    public void Publish(AgentEvent agentEvent)
    {
        Func<RunEventContent>? content = agentEvent switch
        {
            AgentSaid said => () => new RunEventContent.Said(Clean(said.Text, TextLimitBytes)),
            ToolCalled { CallId: { } callId } called => () => new RunEventContent.ToolCall(
                CallId: Clean(callId, NameLimitBytes),
                Tool: Clean(called.ToolName, NameLimitBytes),
                Detail: Clean(called.Detail ?? "", TextLimitBytes)),
            ToolReturned returned => () => new RunEventContent.ToolReturn(
                Clean(returned.CallId, NameLimitBytes), returned.IsError),
            _ => null,
        };
        if (content is not null)
        {
            Send(content, holdsAgentText: true);
        }
    }

    public void Finished(RunOutcome outcome, TimeSpan duration, int? turns, decimal? costUsd) =>
        Send(() => new RunEventContent.Finished(outcome, duration, turns, costUsd));

    /// <summary>
    /// The number is taken before anything can fail, so a dropped event leaves a gap that a reader can see.
    /// Every exception is caught, because one that left here would end the run of the agent.
    /// After a failed redaction the early return drops every event with agent text.
    /// A pattern that timed out once would hold every later line of the agent for as long again.
    /// </summary>
    private void Send(Func<RunEventContent> content, bool holdsAgentText = false)
    {
        var sequence = ++_sequence;

        if (holdsAgentText && _redactionFailed)
        {
            return;
        }

        try
        {
            events.Publish(new RunEvent(run, sequence, clock.GetUtcNow(), Spans.CurrentTraceParent, content()));
        }
        catch (Exception exception)
        {
            LogFirstFailure(sequence, exception);
        }
    }

    /// <summary>Redacted before the cut, because a cut through a token leaves a start of it that no pattern finds.</summary>
    private string Clean(string text, int maxBytes)
    {
        string redacted;
        try
        {
            redacted = redact(text);
        }
        catch
        {
            _redactionFailed = true;
            throw;
        }

        return Text.Shorten(redacted, maxBytes);
    }

    /// <summary>
    /// Only the type of the exception is logged, because its message and its members can hold the text of the event.
    /// The catch around the log call is empty on purpose, because a logger that fails must not end the run either.
    /// </summary>
    private void LogFirstFailure(int sequence, Exception exception)
    {
        if (_failureLogged)
        {
            return;
        }

        _failureLogged = true;
        try
        {
            Log.RunEventDropped(logger: logger, run: run.Value, sequence: sequence, failure: exception.GetType().Name);
        }
        catch (Exception)
        {
        }
    }
}
