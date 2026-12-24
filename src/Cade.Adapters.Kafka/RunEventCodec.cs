using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Application.Runs.Events;
using Cade.Domain.Errors;
using Cade.Domain.Jobs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Adapters.Kafka;

internal static class RunEventCodec
{
    private const int Version = 1;
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffzzz";
    private const string RunStartedType = "run-started";
    private const string AgentSaidType = "agent-said";
    private const string ToolCalledType = "tool-called";
    private const string ToolReturnedType = "tool-returned";
    private const string RunFinishedType = "run-finished";
    private const long LongestDurationMs = long.MaxValue / TimeSpan.TicksPerMillisecond;

    // The relaxed encoder keeps the plus of an offset and text outside ASCII as they are, and no page embeds these bytes.
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static byte[] Write(RunEvent runEvent)
    {
        var head = new RunEventDto(
            V: Version,
            Type: null,
            Run: runEvent.Run.Value,
            Seq: runEvent.Sequence,
            At: runEvent.At.ToString(TimeFormat, CultureInfo.InvariantCulture));
        var dto = runEvent.Content switch
        {
            RunEventContent.TaskRunStarted started => head with
            {
                Type = RunStartedType,
                Kind = RunKindNames.Name(started.Kind),
                Model = started.Model,
                Task = started.Task.Value,
                Attempt = started.Attempt,
            },
            RunEventContent.JobRunStarted started => head with
            {
                Type = RunStartedType,
                Kind = RunKindNames.Name(started.Kind),
                Model = started.Model,
                Job = started.Job.Value,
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
        return JsonSerializer.SerializeToUtf8Bytes(dto, Options);
    }

    // False for a version or a type the codec does not know, for a word of a kind or an outcome it does not know, and for
    // anything that is no such JSON.
    public static bool TryRead(ReadOnlySpan<byte> value, string? traceParent, [NotNullWhen(true)] out RunEvent? runEvent)
    {
        runEvent = null;
        try
        {
            var dto = JsonSerializer.Deserialize<RunEventDto>(value, Options);
            if (dto is not { V: Version, Run: { } run, Seq: { } sequence, At: { } at }
                || !DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
                || ContentOf(dto) is not { } content)
            {
                return false;
            }

            runEvent = new RunEvent(RunId.Parse(run), sequence, time, traceParent, content);
            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidInputException)
        {
            return false;
        }
    }

    private static RunEventContent? ContentOf(RunEventDto dto) => dto switch
    {
        { Type: RunStartedType, Kind: { } word, Model: { } model, Task: { } task, Attempt: { } attempt, Job: null }
            when RunKindNames.TryParse(word, out var kind) && TaskId.TryParse(task, out var id, out _) =>
            new RunEventContent.TaskRunStarted(kind, model, id, attempt),
        { Type: RunStartedType, Kind: { } word, Model: { } model, Task: null, Job: { } job }
            when RunKindNames.TryParse(word, out var kind) =>
            new RunEventContent.JobRunStarted(kind, model, new JobKey(job)),
        { Type: AgentSaidType, Text: { } text } => new RunEventContent.Said(text),
        { Type: ToolCalledType, Call: { } call, Tool: { } tool, Detail: { } detail } =>
            new RunEventContent.ToolCall(CallId: call, Tool: tool, Detail: detail),
        { Type: ToolReturnedType, Call: { } call, Failed: { } failed } => new RunEventContent.ToolReturn(call, failed),
        { Type: RunFinishedType, Outcome: { } word, DurationMs: >= -LongestDurationMs and <= LongestDurationMs }
            when RunOutcomeNames.TryParse(word, out var outcome) =>
            new RunEventContent.Finished(
                outcome, TimeSpan.FromMilliseconds(dto.DurationMs.Value), dto.Turns, dto.CostUsd),
        _ => null,
    };

    // The order of the members is the order on the wire.
    private sealed record RunEventDto(int V, string? Type, string? Run, int? Seq, string? At)
    {
        public string? Kind { get; init; }
        public string? Model { get; init; }
        public string? Task { get; init; }
        public int? Attempt { get; init; }
        public long? Job { get; init; }
        public string? Text { get; init; }
        public string? Call { get; init; }
        public string? Tool { get; init; }
        public string? Detail { get; init; }
        public bool? Failed { get; init; }
        public string? Outcome { get; init; }
        public long? DurationMs { get; init; }
        public int? Turns { get; init; }
        public decimal? CostUsd { get; init; }
    }
}
