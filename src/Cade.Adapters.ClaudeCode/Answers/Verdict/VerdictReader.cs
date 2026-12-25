using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Reviews;

namespace Cade.Adapters.ClaudeCode.Answers.Verdict;

internal static class VerdictReader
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
            new NameConverter<ReviewApproval>(ReviewApprovalNames.TryParse),
            new NameConverter<MergeRecommendation>(MergeRecommendationNames.TryParse),
            new StringConverter(),
        },
    };

    public static ReviewVerdict? Read(JsonElement output) =>
        output.ValueKind == JsonValueKind.Object ? Deserialize(output)?.ToVerdict() : null;

    private static VerdictDto? Deserialize(JsonElement output)
    {
        try
        {
            return output.Deserialize<VerdictDto>(Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
