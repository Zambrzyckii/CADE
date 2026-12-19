using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Reviews;

namespace Cade.Adapters.ClaudeCode;

internal static class VerdictReader
{
    // Claude Code is not trusted to hold its output to ReviewVerdictSchema, so a key the schema does not name, or a key
    // given twice, refuses the whole verdict and no key is smuggled in beside the ones CADE reads.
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

    // GetString throws InvalidOperationException for an escaped lone surrogate, and the serializer rethrows it as JsonException.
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

    private sealed record VerdictDto(
        ReviewApproval Decision, string[] Reasons, MergeRecommendation Recommendation, FindingDto[] Findings)
    {
        public ReviewVerdict? ToVerdict()
        {
            // RespectNullableAnnotations does not reach the items of an array, so a null finding is refused here.
            if (Findings.Any(finding => finding is null))
            {
                return null;
            }

            return ReviewVerdict.TryCreate(
                approval: Decision, reasons: Reasons, recommendation: Recommendation,
                findings: [.. Findings.Select(finding => finding.ToFinding())], verdict: out var verdict, problem: out _)
                ? verdict
                : null;
        }
    }

    private sealed record FindingDto(string Text, string? Path = null)
    {
        public ReviewFinding ToFinding() => new(Text: Text, Path: Path);
    }

    private delegate bool TryParseName<T>(string name, out T value);

    // An unknown spelling refuses the verdict, as the enums of ReviewVerdictSchema do.
    private sealed class NameConverter<T>(TryParseName<T> tryParse) : JsonConverter<T>
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && tryParse(reader.GetString()!, out var value)
                ? value
                : throw new JsonException($"The value is no {typeof(T).Name} name.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }

    // A null is no string either, so a null reason, a null finding text and a present null path refuse the verdict.
    private sealed class StringConverter : JsonConverter<string>
    {
        public override bool HandleNull => true;

        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException("The value is no string.");

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
