using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cade.Adapters.Postgres.Jsonb;

internal sealed class NulReplacingConverter : JsonConverter<string>
{
    private const string Replacement = "�";

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetString();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Replace("\0", Replacement, StringComparison.Ordinal));
}
