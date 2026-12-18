using System.Diagnostics.CodeAnalysis;
using Cade.Domain.Errors;

namespace Cade.Domain;

public sealed record Slug
{
    private Slug(string value) => Value = value;

    public string Value { get; }

    public static bool Follows(string value)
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

    public static bool TryParse(string value, [NotNullWhen(true)] out Slug? slug)
    {
        slug = Follows(value) ? new Slug(value) : null;
        return slug is not null;
    }

    public static Slug Parse(string value) =>
        TryParse(value, out var slug)
            ? slug
            : throw new InvalidInputException($"Slug '{value}' is invalid, it must be lowercase words joined by '-'.");

    public override string ToString() => Value;
}
