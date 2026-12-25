using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Findings;
using Cade.Domain.Findings.Triage;
using Cade.Domain.Repositories;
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

    private sealed record TriageDto(VerdictDto[] Verdicts)
    {
        /// <summary>Null for a null verdict, because RespectNullableAnnotations does not reach the items of an array.</summary>
        public UncheckedTriage? ToTriage() =>
            Verdicts.Any(verdict => verdict is null)
                ? null
                : new UncheckedTriage([.. Verdicts.Select(verdict => verdict.ToVerdict())]);
    }

    private sealed record VerdictDto(
        long FindingId,
        FindingVerdict Verdict,
        string Reason,
        IssueDto? Issue = null,
        long? DuplicateOfFindingId = null,
        int? DuplicateOfIssue = null)
    {
        public UncheckedVerdict ToVerdict() => new(
            Finding: new FindingKey(FindingId),
            Verdict: Verdict,
            Reason: Reason,
            Issue: Issue?.ToIssue(),
            DuplicateOfFinding: DuplicateOfFindingId is { } finding ? new FindingKey(finding) : null,
            DuplicateOfIssue: DuplicateOfIssue is { } issue ? new IssueNumber(issue) : null);
    }

    private sealed record IssueDto(
        string Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area = null, string? OutOfScope = null)
    {
        public UncheckedIssue ToIssue() => new(
            Title: Title, Goal: Goal, AcceptanceCriteria: AcceptanceCriteria, Kind: Kind, Area: Area, OutOfScope: OutOfScope);
    }

    private delegate bool TryParseName<T>(string name, out T value);

    private sealed class NameConverter<T>(TryParseName<T> tryParse) : JsonConverter<T>
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && tryParse(reader.GetString()!, out var value)
                ? value
                : throw new JsonException($"The value is no {typeof(T).Name} name.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }

    /// <summary>A present null refuses the answer, also for an optional member and for an item of an array.</summary>
    private sealed class StringConverter : JsonConverter<string>
    {
        public override bool HandleNull => true;

        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException("The value is no string.");

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
