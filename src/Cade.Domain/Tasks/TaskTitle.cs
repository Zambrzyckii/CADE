using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Cade.Domain.Errors;

namespace Cade.Domain.Tasks;

public sealed record TaskTitle
{
    public const int MinWords = 3;
    public const int MaxWords = 8;

    private TaskTitle(string value) => Value = value;

    public string Value { get; }

    public static bool TryParse(string value, [NotNullWhen(true)] out TaskTitle? title, [NotNullWhen(false)] out string? rule)
    {
        if (value.EnumerateRunes().Any(r => Rune.IsControl(r) || Rune.GetUnicodeCategory(r) == UnicodeCategory.Format))
        {
            return Rejected("the title must not contain control or format characters", out title, out rule);
        }

        var words = value.Split(' ');
        if (words.Length is < MinWords or > MaxWords || words.Any(w => w.Length == 0))
        {
            return Rejected($"the title must have {MinWords} to {MaxWords} words separated by single spaces", out title, out rule);
        }

        if (!char.IsUpper(value[0]))
        {
            return Rejected("the title must start with an uppercase letter", out title, out rule);
        }

        if (value.EndsWith('.'))
        {
            return Rejected("the title must not end with a period", out title, out rule);
        }

        title = new TaskTitle(value);
        rule = null;
        return true;
    }

    public static TaskTitle Parse(string value) =>
        TryParse(value, out var title, out var rule)
            ? title
            : throw new InvalidInputException($"Task title '{value}' is invalid, {rule}.");

    public override string ToString() => Value;

    private static bool Rejected(string reason, out TaskTitle? title, out string? rule)
    {
        title = null;
        rule = reason;
        return false;
    }
}
