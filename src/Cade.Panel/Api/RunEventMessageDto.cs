using System.Text.Json.Serialization;
using Cade.Application.Runs.Events;
using Cade.Domain.Runs;

namespace Cade.Panel.Api;

/// <summary>
/// A member that an event does not have is left out of the JSON.
/// The other answers of the panel write a null instead.
/// </summary>
internal sealed record RunEventMessageDto(int Seq, DateTimeOffset At, string Type)
{
    private const string RunStartedType = "run-started";
    private const string AgentSaidType = "agent-said";
    private const string ToolCalledType = "tool-called";
    private const string ToolReturnedType = "tool-returned";
    private const string RunFinishedType = "run-finished";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Call { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Tool { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Detail { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Failed { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Kind { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Outcome { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DurationMs { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Turns { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CostUsd { get; init; }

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
