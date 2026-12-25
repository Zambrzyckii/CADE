using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Errors;

namespace Cade.Adapters.Postgres;

internal static class Json
{
    private const string Replacement = "�";

    /// <summary>
    /// Not strict about a missing member or a null, because a stored evidence row may hold either.
    /// A codec that needs the strictness copies these options and adds it.
    /// </summary>
    internal static readonly JsonSerializerOptions Database = new(JsonSerializerDefaults.Web)
    {
        Converters = { new NulReplacingConverter() },
    };

    /// <summary>Returns null for a document that is the JSON null, so that each codec gives that case its own message.</summary>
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

    /// <summary>
    /// Replaces every NUL on write, because jsonb cannot hold the escape \u0000 and would refuse the whole document.
    /// </summary>
    private sealed class NulReplacingConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString();

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Replace("\0", Replacement, StringComparison.Ordinal));
    }
}
