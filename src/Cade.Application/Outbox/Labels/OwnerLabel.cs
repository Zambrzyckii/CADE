using System.Diagnostics.CodeAnalysis;
using Cade.Application.Intake.Labels;
using Cade.Domain.Errors;

namespace Cade.Application.Outbox.Labels;

public sealed record OwnerLabel
{
    public const int MaxLength = 50;

    private const char LineSeparator = '\u2028';
    private const char ParagraphSeparator = '\u2029';

    private static readonly string[] AddressSteps = [".", ".."];

    private static readonly string Rule =
        $"it must be 1 to {MaxLength} characters with no control character, no line break and no space at either end, " +
        "neither a single dot nor two dots, and no label of CADE";

    private OwnerLabel(string value) => Value = value;

    public string Value { get; }

    public static bool TryParse(string value, [NotNullWhen(true)] out OwnerLabel? label, [NotNullWhen(false)] out string? rule)
    {
        if (!Follows(value))
        {
            label = null;
            rule = Rule;
            return false;
        }

        label = new OwnerLabel(value);
        rule = null;
        return true;
    }

    public static OwnerLabel Parse(string value) =>
        Follows(value)
            ? new OwnerLabel(value)
            : throw new InvalidInputException($"Label '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value)
    {
        if (value.Length is 0 or > MaxLength || value != value.Trim())
        {
            return false;
        }

        if (value.Any(c => char.IsControl(c) || c is LineSeparator or ParagraphSeparator))
        {
            return false;
        }

        if (AddressSteps.Contains(value))
        {
            return false;
        }

        return !AgentLabels.Writable.Append(AgentLabels.Start).Contains(value, StringComparer.OrdinalIgnoreCase);
    }
}
