using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Reviews;

namespace Cade.Adapters.ClaudeCode;

internal static class VerdictReader
{
    /// <summary>
    /// A key <see cref="ReviewVerdictSchema"/> does not name or a key given twice refuses the whole verdict.
    /// Claude Code is not trusted to hold to the schema, and no key may be smuggled in beside the ones CADE reads.
    /// </summary>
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

    /// <summary>
    /// Catching JsonException is enough for an escaped lone surrogate too.
    /// The serializer rethrows as JsonException the InvalidOperationException that GetString throws for it.
    /// </summary>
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
        /// <summary>Null for a null finding, because RespectNullableAnnotations does not reach the items of an array.</summary>
        public ReviewVerdict? ToVerdict()
        {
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

    /// <summary>An unknown spelling refuses the answer.</summary>
    private sealed class NameConverter<T>(TryParseName<T> tryParse) : JsonConverter<T>
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && tryParse(reader.GetString()!, out var value)
                ? value
                : throw new JsonException($"The value is no {typeof(T).Name} name.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// A null is no string, so a present null refuses the answer, also for an optional member and for an item of an array.
    /// </summary>
    private sealed class StringConverter : JsonConverter<string>
    {
        public override bool HandleNull => true;

        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException("The value is no string.");

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
