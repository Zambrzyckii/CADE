using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Errors;

namespace Cade.Adapters.Postgres;

internal static class Json
{
    private const string Replacement = "�";

    // Strictness stays with each codec that copies these options, because a stored evidence row may omit a member or
    // hold null where the payload rules refuse it.
    internal static readonly JsonSerializerOptions Database = new(JsonSerializerDefaults.Web)
    {
        Converters = { new NulReplacingConverter() },
    };

    // A document that is the JSON null reads as null, so each codec gives that case its own message.
    internal static T? Read<T>(string json, JsonSerializerOptions options, string table, string key, string what)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, options);
        }
        catch (JsonException exception)
        {
            throw new StoredDataException(
                table: table, key: key, reason: $"its {what} is invalid: {exception.Message.TrimEnd('.')}",
                innerException: exception);
        }
    }

    // jsonb cannot hold the escape \u0000, so a NUL in any string would fail the whole write.
    private sealed class NulReplacingConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString();

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Replace("\0", Replacement, StringComparison.Ordinal));
    }
}
