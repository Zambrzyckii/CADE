using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Errors;

namespace Cade.Adapters.Postgres.Jsonb;

internal static class Json
{
    private const string Replacement = "�";

    internal static readonly JsonSerializerOptions Database = new(JsonSerializerDefaults.Web)
    {
        Converters = { new NulReplacingConverter() },
    };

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

    private sealed class NulReplacingConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString();

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Replace("\0", Replacement, StringComparison.Ordinal));
    }
}
