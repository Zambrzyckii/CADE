using Cade.Domain.Errors;

namespace Cade.Application.Sandbox;

public sealed record ImageReference
{
    private const string Rule = "it must not be empty or contain whitespace";

    private ImageReference(string value) => Value = value;

    public string Value { get; }

    public string? Tag
    {
        get
        {
            var colon = Value.LastIndexOf(':');
            return colon > Value.LastIndexOf('/') ? Value[(colon + 1)..] : null;
        }
    }

    public static ImageReference Parse(string value) =>
        Follows(value)
            ? new ImageReference(value)
            : throw new InvalidInputException($"Image reference '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => value.Length > 0 && !value.Any(char.IsWhiteSpace);
}
