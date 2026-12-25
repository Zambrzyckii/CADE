using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Adapters.ClaudeCode.Answers;
using Cade.Application.Agents;
using Cade.Domain.Agents;

namespace Cade.Adapters.ClaudeCode.StreamJson;

internal static class StreamJsonParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
        Converters =
        {
            new ScalarOrAbsentConverter<string?>(StringOrAbsent),
            new ScalarOrAbsentConverter<bool?>(BooleanOrAbsent),
            new ScalarOrAbsentConverter<int?>(Int32OrAbsent),
            new ScalarOrAbsentConverter<long?>(Int64OrAbsent),
            new ScalarOrAbsentConverter<decimal?>(DecimalOrAbsent),
        },
    };

    public static IReadOnlyList<AgentEvent> Parse(string line, AnswerKind? answer)
    {
        try
        {
            return Read<EventDto>(line) switch
            {
                { Type: "system", Subtype: "init" } => ParseInit(line),
                { Type: "assistant" } => ParseAssistant(line),
                { Type: "user" } => ParseUser(line),
                { Type: "result" } => ParseResult(line, answer),
                _ => []
            };
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static T? Read<T>(string line) => JsonSerializer.Deserialize<T>(line, Options);

    private static IReadOnlyList<AgentEvent> ParseInit(string line) =>
        Read<InitDto>(line) is { SessionId: { } sessionId, Model: { } model } init
            ? [new SessionStarted(SessionId: sessionId, Model: model, CliVersion: init.ClaudeCodeVersion)]
            : [];

    private static List<AgentEvent> ParseAssistant(string line)
    {
        var events = new List<AgentEvent>();
        foreach (var item in ReadContent(line))
        {
            switch (item)
            {
                case { Type: "text", Text: { Length: > 0 } text }:
                    events.Add(new AgentSaid(text));
                    break;
                case { Type: "tool_use", Name: { } name }:
                    events.Add(new ToolCalled(ToolName: name, CallId: item.Id, Detail: item.Input?.Detail));
                    break;
            }
        }

        return events;
    }

    private static List<AgentEvent> ParseUser(string line)
    {
        var events = new List<AgentEvent>();
        foreach (var item in ReadContent(line))
        {
            if (item is { Type: "tool_result", ToolUseId: { } callId })
            {
                events.Add(new ToolReturned(callId, item.IsError ?? false));
            }
        }

        return events;
    }

    private static IReadOnlyList<ContentItemDto> ReadContent(string line) => Read<TurnDto>(line)?.Message?.Content ?? [];

    private static IReadOnlyList<AgentEvent> ParseResult(string line, AnswerKind? answer)
    {
        var result = Read<ResultDto>(line);
        if (result is not { SessionId: { } sessionId, Subtype: { } subtype, IsError: { } isError, NumTurns: { } numTurns })
        {
            return [];
        }

        var finished = new SessionFinished(
            SessionId: sessionId,
            Subtype: subtype,
            IsError: isError,
            NumTurns: numTurns,
            TotalCostUsd: result.TotalCostUsd,
            DurationMs: result.DurationMs,
            StopReason: result.StopReason);

        return answer is { } kind && result.StructuredOutput is { } output && StructuredAnswers.Read(kind, output) is { } read
            ? [finished, new AnswerReturned(read)]
            : [finished];
    }

    /// <summary>Absent also for an escaped lone surrogate, for which GetString throws InvalidOperationException.</summary>
    private static string? StringOrAbsent(Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            return null;
        }

        try
        {
            return reader.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static bool? BooleanOrAbsent(Utf8JsonReader reader) =>
        reader.TokenType is JsonTokenType.True or JsonTokenType.False ? reader.GetBoolean() : null;

    private static int? Int32OrAbsent(Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value) ? value : null;

    private static long? Int64OrAbsent(Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var value) ? value : null;

    private static decimal? DecimalOrAbsent(Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetDecimal(out var value) ? value : null;

    internal static T? ObjectOrAbsent<T>(ref Utf8JsonReader reader, JsonSerializerOptions options)
        where T : class
    {
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            return JsonSerializer.Deserialize<T>(ref reader, options);
        }

        reader.Skip();
        return null;
    }
}
