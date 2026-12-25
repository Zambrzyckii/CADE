using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cade.Adapters.ClaudeCode.Answers;

/// <summary>A present null refuses the answer, also for an optional member and for an item of an array.</summary>
internal sealed class StringConverter : JsonConverter<string>
{
    public override bool HandleNull => true;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException("The value is no string.");

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        throw new NotSupportedException();
}
