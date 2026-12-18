using System.Diagnostics.CodeAnalysis;
using Cade.Domain.Errors;

namespace Cade.Domain.Harness;

public sealed record ProjectName
{
    private ProjectName(string value) => Value = value;

    public string Value { get; }

    public static bool TryParse(string value, [NotNullWhen(true)] out ProjectName? name)
    {
        name = Slug.Follows(value) ? new ProjectName(value) : null;
        return name is not null;
    }

    public static ProjectName Parse(string value) =>
        TryParse(value, out var name)
            ? name
            : throw new InvalidInputException($"Project '{value}' is invalid, it must be lowercase words joined by '-'.");

    public override string ToString() => Value;
}
