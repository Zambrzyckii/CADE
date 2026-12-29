using System.Diagnostics.CodeAnalysis;
using Cade.Domain.Errors;

namespace Cade.Domain.Tasks;

public sealed record TaskId
{
    private const string Rule = "it must be lowercase words joined by '-'";

    private TaskId(string value) => Value = value;

    public string Value { get; }

    public static bool TryParse(string value, [NotNullWhen(true)] out TaskId? id, [NotNullWhen(false)] out string? rule)
    {
        if (!Follows(value))
        {
            id = null;
            rule = Rule;
            return false;
        }

        id = new TaskId(value);
        rule = null;
        return true;
    }

    public static TaskId Parse(string value) =>
        Follows(value)
            ? new TaskId(value)
            : throw new InvalidInputException($"Task id '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => Slug.Follows(value);
}

broken on purpose
