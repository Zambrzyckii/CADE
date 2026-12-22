using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Findings;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Adapters.ClaudeCode;

internal static class TriageReader
{
    // The options of VerdictReader. A key TriageSchema does not name or a key given twice refuses the whole triage, so no
    // key is smuggled in beside the ones CADE reads.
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

    // Null when the output breaks TriageSchema. The adapter does not know which findings the run was given, so every rule
    // beyond the shape waits for TriageAnswer.Create, the title of an issue included.
    public static UncheckedTriage? Read(JsonElement output) =>
        output.ValueKind == JsonValueKind.Object ? Deserialize(output)?.ToTriage() : null;

    // GetString throws InvalidOperationException for an escaped lone surrogate, and the serializer rethrows it as JsonException.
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
        // RespectNullableAnnotations does not reach the items of an array, so a null verdict is refused here.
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

    // An unknown spelling refuses the triage, as the enums of TriageSchema do. The word epic is read, so that the rule of
    // the answer that refuses an epic can name the finding.
    private sealed class NameConverter<T>(TryParseName<T> tryParse) : JsonConverter<T>
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && tryParse(reader.GetString()!, out var value)
                ? value
                : throw new JsonException($"The value is no {typeof(T).Name} name.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }

    // A null is no string either, so a null reason and a present null area or out of scope refuse the triage.
    private sealed class StringConverter : JsonConverter<string>
    {
        public override bool HandleNull => true;

        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException("The value is no string.");

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
