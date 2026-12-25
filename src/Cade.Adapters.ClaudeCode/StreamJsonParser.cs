using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Application.Agents;
using Cade.Domain.Agents;

namespace Cade.Adapters.ClaudeCode;

internal static class StreamJsonParser
{
    /// <summary>
    /// A field no DTO names is skipped, because Claude Code adds fields to its events between versions.
    /// A field of another JSON kind than its member expects, or a number outside the range of the member, reads as absent.
    /// An optional member then stays null, and a missing required member drops its event.
    /// </summary>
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

    /// <summary>The result line yields an answer only of the kind that answer names, and none when answer is null.</summary>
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

    private static T? ObjectOrAbsent<T>(ref Utf8JsonReader reader, JsonSerializerOptions options)
        where T : class
    {
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            return JsonSerializer.Deserialize<T>(ref reader, options);
        }

        reader.Skip();
        return null;
    }

    private sealed record EventDto(string? Type, string? Subtype);

    private sealed record InitDto(string? SessionId, string? Model, string? ClaudeCodeVersion);

    private sealed record TurnDto(
        [property: JsonConverter(typeof(ObjectOrAbsentConverter<MessageDto>))] MessageDto? Message);

    private sealed record MessageDto(
        [property: JsonConverter(typeof(ObjectsOrAbsentConverter<ContentItemDto>))] IReadOnlyList<ContentItemDto>? Content);

    private sealed record ContentItemDto(
        string? Type,
        string? Name,
        string? Text,
        string? Id,
        [property: JsonConverter(typeof(ObjectOrAbsentConverter<ToolInputDto>))] ToolInputDto? Input,
        string? ToolUseId,
        bool? IsError);

    private sealed record ToolInputDto(
        string? Command,
        string? FilePath,
        string? NotebookPath,
        string? Path,
        string? Pattern,
        string? Url,
        string? Query,
        string? Description)
    {
        public string? Detail => Command ?? FilePath ?? NotebookPath ?? Path ?? Pattern ?? Url ?? Query ?? Description;
    }

    private sealed record ResultDto(
        string? SessionId,
        string? Subtype,
        bool? IsError,
        int? NumTurns,
        decimal? TotalCostUsd,
        long? DurationMs,
        string? StopReason,
        JsonElement? StructuredOutput);

    private sealed class ScalarOrAbsentConverter<T>(Func<Utf8JsonReader, T> read) : JsonConverter<T>
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var value = read(reader);
            reader.Skip();
            return value;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// Named on the DTO member, because on <see cref="Options"/> it would be called again for the type it hands back.
    /// </summary>
    private sealed class ObjectOrAbsentConverter<T> : JsonConverter<T>
        where T : class
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            ObjectOrAbsent<T>(ref reader, options);

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }

    /// <summary>An item that is no object is skipped, so that the other tool calls of the line still count.</summary>
    private sealed class ObjectsOrAbsentConverter<T> : JsonConverter<IReadOnlyList<T>>
        where T : class
    {
        public override IReadOnlyList<T>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                reader.Skip();
                return null;
            }

            var items = new List<T>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (ObjectOrAbsent<T>(ref reader, options) is { } item)
                {
                    items.Add(item);
                }
            }

            return items;
        }

        public override void Write(Utf8JsonWriter writer, IReadOnlyList<T> value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
