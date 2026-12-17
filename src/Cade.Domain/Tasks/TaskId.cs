using System.Diagnostics.CodeAnalysis;
using Cade.Domain.Errors;

namespace Cade.Domain.Tasks;

public sealed record TaskId
{
    private TaskId(string value) => Value = value;

    public string Value { get; }

    public static bool TryParse(string value, [NotNullWhen(true)] out TaskId? id)
    {
        id = Slug.Follows(value) ? new TaskId(value) : null;
        return id is not null;
    }

    public static TaskId Parse(string value) =>
        TryParse(value, out var id)
            ? id
            : throw new InvalidInputException($"Task id '{value}' must be lowercase words joined by '-'.");

    public override string ToString() => Value;
}
