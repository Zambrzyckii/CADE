using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Planning;
using Cade.Domain.Tasks;

namespace Cade.Adapters.ClaudeCode.Answers.Split;

internal static class SplitReader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters =
        {
            new NameConverter<TaskKind>(TaskKindNames.TryParse),
            new StringConverter(),
        },
    };

    public static SplitAnswer? Read(JsonElement output) =>
        output.ValueKind == JsonValueKind.Object ? Deserialize(output)?.ToAnswer() : null;

    private static SplitDto? Deserialize(JsonElement output)
    {
        try
        {
            return output.Deserialize<SplitDto>(Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
