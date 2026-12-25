using System.Text.Json;
using System.Text.Json.Serialization;
using static Cade.Adapters.ClaudeCode.StreamJson.StreamJsonParser;

namespace Cade.Adapters.ClaudeCode.StreamJson;

/// <summary>
/// On <see cref="Options"/> this converter would be called again for the type it hands back, so the DTO members name it.
/// </summary>
internal sealed class ObjectOrAbsentConverter<T> : JsonConverter<T>
    where T : class
{
    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ObjectOrAbsent<T>(ref reader, options);

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        throw new NotSupportedException();
}
