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

    /// <summary>The relaxed encoder keeps the plus of an offset and text outside ASCII. No page embeds these bytes.</summary>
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

    public static bool TryRead(ReadOnlySpan<byte> value, string? traceParent, [NotNullWhen(true)] out RunEvent? runEvent)
    {
        runEvent = null;
        try
        {
            var dto = JsonSerializer.Deserialize<RunEventDto>(value, Options);
            if (dto is not { V: Version, Run: { } run, Seq: { } sequence, At: { } at })
            {
                return false;
            }

            if (!DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time))
            {
                return false;
            }

            if (ContentOf(dto) is not { } content)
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

    private static RunEventContent? ContentOf(RunEventDto dto) => dto.Type switch
    {
        RunStartedType => StartedOf(dto),
        AgentSaidType => SaidOf(dto),
        ToolCalledType => ToolCallOf(dto),
        ToolReturnedType => ToolReturnOf(dto),
        RunFinishedType => FinishedOf(dto),
        _ => null,
    };

    private static RunEventContent? StartedOf(RunEventDto dto)
    {
        if (dto.Kind is not { } word || dto.Model is not { } model || !RunKindNames.TryParse(word, out var kind))
        {
            return null;
        }

        if (dto.Job is { } job)
        {
            return dto.Task is null ? new RunEventContent.JobRunStarted(kind, model, new JobKey(job)) : null;
        }

        if (dto.Task is not { } task || dto.Attempt is not { } attempt || !TaskId.TryParse(task, out var id, out _))
        {
            return null;
        }

        return new RunEventContent.TaskRunStarted(kind, model, id, attempt);
    }

    private static RunEventContent.Said? SaidOf(RunEventDto dto) =>
        dto.Text is { } text ? new RunEventContent.Said(text) : null;

    private static RunEventContent.ToolCall? ToolCallOf(RunEventDto dto)
    {
        if (dto.Call is not { } call || dto.Tool is not { } tool || dto.Detail is not { } detail)
        {
            return null;
        }

        return new RunEventContent.ToolCall(CallId: call, Tool: tool, Detail: detail);
    }

    private static RunEventContent.ToolReturn? ToolReturnOf(RunEventDto dto)
    {
        if (dto.Call is not { } call || dto.Failed is not { } failed)
        {
            return null;
        }

        return new RunEventContent.ToolReturn(call, failed);
    }

    private static RunEventContent.Finished? FinishedOf(RunEventDto dto)
    {
        if (dto.Outcome is not { } word || !RunOutcomeNames.TryParse(word, out var outcome))
        {
            return null;
        }

        if (dto.DurationMs is not { } milliseconds || milliseconds < -LongestDurationMs || milliseconds > LongestDurationMs)
        {
            return null;
        }

        return new RunEventContent.Finished(outcome, TimeSpan.FromMilliseconds(milliseconds), dto.Turns, dto.CostUsd);
    }
}
