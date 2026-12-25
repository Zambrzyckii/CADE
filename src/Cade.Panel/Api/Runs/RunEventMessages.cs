using Cade.Application.Runs.Events;
using Cade.Domain.Runs;

namespace Cade.Panel.Api.Runs;

internal static class RunEventMessages
{
    private const string RunStartedType = "run-started";
    private const string AgentSaidType = "agent-said";
    private const string ToolCalledType = "tool-called";
    private const string ToolReturnedType = "tool-returned";
    private const string RunFinishedType = "run-finished";

    public static RunEventMessageDto For(RunEvent runEvent)
    {
        var head = new RunEventMessageDto(Seq: runEvent.Sequence, At: runEvent.At.ToUniversalTime(), Type: "");
        return runEvent.Content switch
        {
            RunEventContent.TaskRunStarted started => head with
            {
                Type = RunStartedType,
                Kind = RunKindNames.Name(started.Kind),
                Model = started.Model,
            },
            RunEventContent.JobRunStarted started => head with
            {
                Type = RunStartedType,
                Kind = RunKindNames.Name(started.Kind),
                Model = started.Model,
            },
            RunEventContent.Said said => head with { Type = AgentSaidType, Text = said.Text },
            RunEventContent.ToolCall call => head with
            {
                Type = ToolCalledType,
                Call = call.CallId,
                Tool = call.Tool,
                Detail = call.Detail,
            },
            RunEventContent.ToolReturn returned => head with
            {
                Type = ToolReturnedType,
                Call = returned.CallId,
                Failed = returned.IsError,
            },
            RunEventContent.Finished finished => head with
            {
                Type = RunFinishedType,
                Outcome = RunOutcomeNames.Name(finished.Outcome),
                DurationMs = (long)finished.Duration.TotalMilliseconds,
                Turns = finished.Turns,
                CostUsd = finished.CostUsd,
            },
            _ => throw new ArgumentOutOfRangeException(
                nameof(runEvent), runEvent.Content.GetType(), "Unknown run event content."),
        };
    }
}
