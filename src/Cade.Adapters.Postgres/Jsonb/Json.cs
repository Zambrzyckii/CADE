using System.Text.Json;
using Cade.Domain.Errors;

namespace Cade.Adapters.Postgres.Jsonb;

internal static class Json
{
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
}
