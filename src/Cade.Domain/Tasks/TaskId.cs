using System.Diagnostics.CodeAnalysis;
using Cade.Domain.Errors;

namespace Cade.Domain.Tasks;

public sealed record TaskId
{
    private TaskId(string value) => Value = value;

    public string Value { get; }

    public static bool TryParse(string value, [NotNullWhen(true)] out TaskId? id)
    {
        id = IsValid(value) ? new TaskId(value) : null;
        return id is not null;
    }

    public static TaskId Parse(string value) =>
        TryParse(value, out var id)
            ? id
            : throw new InvalidInputException($"Task id '{value}' must be lowercase words joined by '-'.");

    public override string ToString() => Value;

    private static bool IsValid(string value)
    {
        if (value.Length == 0 || value[0] == '-' || value[^1] == '-')
        {
            return false;
        }

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            var isWordCharacter = c is >= 'a' and <= 'z' or >= '0' and <= '9';
            if (!isWordCharacter && (c != '-' || value[i - 1] == '-'))
            {
                return false;
            }
        }

        return true;
    }
}
