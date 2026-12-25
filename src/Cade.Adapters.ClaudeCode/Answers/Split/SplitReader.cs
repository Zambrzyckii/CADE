using System.Globalization;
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

    private sealed record SplitDto(ChildDto[] Children)
    {
        /// <summary>Null for a null child, because RespectNullableAnnotations does not reach the items of an array.</summary>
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
