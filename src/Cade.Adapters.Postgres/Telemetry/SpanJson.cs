using System.Text.Json;
using Cade.Adapters.Postgres.Jsonb;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Telemetry;
using Cade.Domain.Errors;

namespace Cade.Adapters.Postgres.Telemetry;

internal static class SpanJson
{
    private const string SpansTable = "spans";

    public static string Attributes(SpanRecord span)
    {
        var attributes = new Dictionary<string, object>();
        foreach (var (name, text) in span.Texts)
        {
            attributes[name] = text;
        }

        foreach (var (name, number) in span.Numbers)
        {
            attributes[name] = number;
        }

        return JsonSerializer.Serialize(attributes, Json.Database);
    }

    public static string Events(SpanRecord span)
    {
        var marks = span.Marks.Select(mark => mark with { At = mark.At.ToUniversalTime() });
        return JsonSerializer.Serialize(marks, Json.Database);
    }

    // Throws a StoredDataException that names the table and both ids when a value is neither a string nor a number.
    public static SpanRecord Read(SpanSelectRow row)
    {
        var key = $"{row.TraceId}/{row.SpanId}";
        var attributes = Document<Dictionary<string, JsonElement>>(key, what: "attributes", json: row.Attributes);
        var marks = Document<SpanMark[]>(key, what: "events", json: row.Events);

        var texts = new Dictionary<string, string>();
        var numbers = new Dictionary<string, double>();
        foreach (var (name, value) in attributes)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.String:
                    texts[name] = value.GetString()!;
                    break;
                case JsonValueKind.Number:
                    numbers[name] = value.GetDouble();
                    break;
                default:
                    throw new StoredDataException(
                        table: SpansTable, key: key, reason: $"its attribute {name} is neither a string nor a number");
            }
        }

        return new SpanRecord(
            TraceId: row.TraceId,
            SpanId: row.SpanId,
            ParentSpanId: row.ParentSpanId,
            Name: row.Name,
            StartedAt: TaskSql.ToUtc(row.StartedAt),
            Duration: TimeSpan.FromMilliseconds(row.DurationMs),
            Failed: row.Failed,
            Texts: texts,
            Numbers: numbers,
            Marks: marks);
    }

    private static T Document<T>(string key, string what, string json)
        where T : class =>
        Json.Read<T>(json, Json.Database, table: SpansTable, key: key, what: what)
            ?? throw new StoredDataException(table: SpansTable, key: key, reason: $"its {what} is empty");
}
