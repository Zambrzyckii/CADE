using System.Text.Json;
using Cade.Domain.Agents;

namespace Cade.Adapters.ClaudeCode;

internal static class StreamJsonParser
{
    public static IReadOnlyList<AgentEvent> Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            return GetString(root, "type") switch
            {
                "system" when GetString(root, "subtype") == "init" => ParseInit(root),
                "assistant" => ParseAssistant(root),
                "result" => ParseResult(root),
                _ => []
            };
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static IReadOnlyList<AgentEvent> ParseInit(JsonElement root)
    {
        var sessionId = GetString(root, "session_id");
        var model = GetString(root, "model");
        if (sessionId is null || model is null)
        {
            return [];
        }

        return [new SessionStarted(sessionId, model, GetString(root, "claude_code_version"))];
    }

    private static List<AgentEvent> ParseAssistant(JsonElement root)
    {
        if (!TryGet(root, "message", JsonValueKind.Object, out var message)
            || !TryGet(message, "content", JsonValueKind.Array, out var content))
        {
            return [];
        }

        var events = new List<AgentEvent>();
        foreach (var item in content.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && GetString(item, "type") == "tool_use"
                && GetString(item, "name") is { } name)
            {
                events.Add(new ToolCalled(name));
            }
        }

        return events;
    }

    private static IReadOnlyList<AgentEvent> ParseResult(JsonElement root)
    {
        var sessionId = GetString(root, "session_id");
        var subtype = GetString(root, "subtype");
        if (sessionId is null
            || subtype is null
            || !TryGetBool(root, "is_error", out var isError)
            || !TryGet(root, "num_turns", JsonValueKind.Number, out var turns)
            || !turns.TryGetInt32(out var numTurns))
        {
            return [];
        }

        var finished = new SessionFinished(
            SessionId: sessionId,
            Subtype: subtype,
            IsError: isError,
            NumTurns: numTurns,
            TotalCostUsd: TryGet(root, "total_cost_usd", JsonValueKind.Number, out var cost)
                && cost.TryGetDecimal(out var costUsd)
                    ? costUsd
                    : null,
            DurationMs: TryGet(root, "duration_ms", JsonValueKind.Number, out var duration)
                && duration.TryGetInt64(out var durationMs)
                    ? durationMs
                    : null,
            StopReason: GetString(root, "stop_reason"));

        return TryGet(root, "structured_output", JsonValueKind.Object, out var output)
            && VerdictReader.Read(output) is { } verdict
                ? [finished, new VerdictReturned(verdict)]
                : [finished];
    }

    internal static string? GetString(JsonElement element, string name) =>
        TryGet(element, name, JsonValueKind.String, out var value) ? ReadString(value) : null;

    internal static string? ReadString(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    internal static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        try
        {
            return element.TryGetProperty(name, out value);
        }
        catch (InvalidOperationException)
        {
            value = default;
            return false;
        }
    }

    private static bool TryGetBool(JsonElement element, string name, out bool result)
    {
        result = false;
        if (!TryGetProperty(element, name, out var value))
        {
            return false;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.True:
                result = true;
                return true;
            case JsonValueKind.False:
                return true;
            default:
                return false;
        }
    }

    private static bool TryGet(JsonElement element, string name, JsonValueKind kind, out JsonElement value)
    {
        if (TryGetProperty(element, name, out value) && value.ValueKind == kind)
        {
            return true;
        }

        value = default;
        return false;
    }
}
