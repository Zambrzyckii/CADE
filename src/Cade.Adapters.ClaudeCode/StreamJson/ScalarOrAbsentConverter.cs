using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cade.Adapters.ClaudeCode.StreamJson;

internal sealed class ScalarOrAbsentConverter<T>(Func<Utf8JsonReader, T> read) : JsonConverter<T>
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
