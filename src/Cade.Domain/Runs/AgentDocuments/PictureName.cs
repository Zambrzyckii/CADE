using System.Diagnostics.CodeAnalysis;
using Cade.Domain.Errors;

namespace Cade.Domain.Runs.AgentDocuments;

public sealed record PictureName
{
    public const int MaxLength = 64;

    private static readonly string Rule =
        $"it must be at most {MaxLength} lower-case letters, digits, '-', '_' and exactly one dot, " +
        "start with a letter or a digit and end in .png, .jpg, .jpeg, .gif or .webp";

    private static readonly Dictionary<string, PictureFormat> Endings = new(StringComparer.Ordinal)
    {
        ["png"] = PictureFormat.Png,
        ["jpg"] = PictureFormat.Jpeg,
        ["jpeg"] = PictureFormat.Jpeg,
        ["gif"] = PictureFormat.Gif,
        ["webp"] = PictureFormat.WebP,
    };

    private PictureName(string value)
    {
        Value = value;
        Format = Endings[value[(value.IndexOf('.') + 1)..]];
    }

    public string Value { get; }

    public PictureFormat Format { get; }

    public static bool TryParse(string value, [NotNullWhen(true)] out PictureName? name, [NotNullWhen(false)] out string? rule)
    {
        if (!Follows(value))
        {
            name = null;
            rule = Rule;
            return false;
        }

        name = new PictureName(value);
        rule = null;
        return true;
    }

    public static PictureName Parse(string value) =>
        Follows(value)
            ? new PictureName(value)
            : throw new InvalidInputException($"Picture name '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value)
    {
        if (value.Length > MaxLength || value is not [>= 'a' and <= 'z' or >= '0' and <= '9', ..])
        {
            return false;
        }

        if (!value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_' or '.'))
        {
            return false;
        }

        return value.Split('.') is [_, var ending] && Endings.ContainsKey(ending);
    }
}
