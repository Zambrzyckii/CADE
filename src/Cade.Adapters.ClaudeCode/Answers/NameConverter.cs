using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cade.Adapters.ClaudeCode.Answers;

internal sealed class NameConverter<T>(TryParseName<T> tryParse) : JsonConverter<T>
{
    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && tryParse(reader.GetString()!, out var value)
            ? value
            : throw new JsonException($"The value is no {typeof(T).Name} name.");

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        throw new NotSupportedException();
}
