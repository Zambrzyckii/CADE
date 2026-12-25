using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Findings;
using Cade.Domain.Findings.Triage;
using Cade.Domain.Tasks;

namespace Cade.Adapters.ClaudeCode.Answers.Triage;

internal static class TriageReader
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
            new NameConverter<FindingVerdict>(FindingVerdictNames.TryParse),
            new NameConverter<TaskKind>(TaskKindNames.TryParse),
            new StringConverter(),
        },
    };

    public static UncheckedTriage? Read(JsonElement output) =>
        output.ValueKind == JsonValueKind.Object ? Deserialize(output)?.ToTriage() : null;

    private static TriageDto? Deserialize(JsonElement output)
    {
        try
        {
            return output.Deserialize<TriageDto>(Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
