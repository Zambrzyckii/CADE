using Cade.Domain.Errors;

namespace Cade.Application.Sandbox;

public sealed record ImageReference
{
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
        value.Length == 0 || value.Any(char.IsWhiteSpace)
            ? throw new InvalidInputException($"Image reference '{value}' must not be empty or contain whitespace.")
            : new ImageReference(value);

    public override string ToString() => Value;
}
