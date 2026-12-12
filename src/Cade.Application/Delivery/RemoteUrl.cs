using Cade.Domain.Errors;

namespace Cade.Application.Delivery;

public sealed record RemoteUrl
{
    private RemoteUrl(string value) => Value = value;

    public string Value { get; }

    public static RemoteUrl Parse(string value) =>
        value.Length > 0 && !value.Any(char.IsWhiteSpace)
            ? new RemoteUrl(value)
            : throw new InvalidInputException($"Remote URL '{value}' must not be empty or contain whitespace.");

    public override string ToString() => Value;
}
