using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Planning;
using Cade.Domain.Tasks;

namespace Cade.Adapters.ClaudeCode;

internal static class SplitReader
{
    /// <summary>
    /// A key <see cref="SplitSchema"/> does not name, a key given twice or a null refuses the whole split.
    /// So no key is smuggled in beside the ones CADE reads.
    /// The converter of <see cref="TaskKind"/> reads the word epic, which the schema does not offer.
    /// So the rule of the split that refuses an epic child can name it.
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
            new NameConverter<TaskKind>(TaskKindNames.TryParse),
            new StringConverter(),
        },
    };

    /// <summary>
    /// Null for output that breaks <see cref="SplitSchema"/>.
    /// <see cref="SplitAnswer.Refused"/> for output that breaks a rule of the split.
    /// </summary>
    public static SplitAnswer? Read(JsonElement output) =>
        output.ValueKind == JsonValueKind.Object ? Deserialize(output)?.ToAnswer() : null;

    /// <summary>
    /// Catching JsonException is enough for an escaped lone surrogate too.
    /// The serializer rethrows as JsonException the InvalidOperationException that GetString throws for it.
    /// </summary>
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

    private sealed record SplitDto(ChildDto[] Children)
    {
        /// <summary>
        /// Null for a null child, because RespectNullableAnnotations does not reach the items of an array.
        /// A broken title refuses the split, because a title is a rule of the task spec that the planner can fix.
        /// The titles are tested first, because without every title no child can be built to test the other rules.
        /// </summary>
        public SplitAnswer? ToAnswer()
        {
            if (Children.Any(child => child is null))
            {
                return null;
            }

            var titleProblems = Children
                .Select((child, index) => TaskTitle.TryParse(child.Title, out _, out var rule)
                    ? null
                    : string.Create(CultureInfo.InvariantCulture, $"child {index + 1}: {rule}"))
                .OfType<string>()
                .ToList();
            if (titleProblems.Count > 0)
            {
                return new SplitAnswer.Refused(titleProblems);
            }

            return SplitProposal.TryCreate([.. Children.Select(child => child.ToChild())], out var proposal, out var problems)
                ? new SplitAnswer.Accepted(proposal)
                : new SplitAnswer.Refused(problems);
        }
    }

    private sealed record ChildDto(
        string Title,
        string Goal,
        string AcceptanceCriteria,
        TaskKind Kind,
        int[] DependsOn,
        string? Area = null,
        string? OutOfScope = null)
    {
        public SplitChild ToChild() => new(
            new IssueBody(
                Title: TaskTitle.Parse(Title),
                Goal: Goal,
                AcceptanceCriteria: AcceptanceCriteria,
                Kind: Kind,
                Area: Area,
                OutOfScope: OutOfScope),
            DependsOn);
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
