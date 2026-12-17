using Cade.Domain.Errors;

namespace Cade.Domain.Secrets;

public sealed record SecretKey
{
    private const string Rule = "it must be uppercase ASCII letters, digits and '_', and start with a letter";

    private SecretKey(string value) => Value = value;

    public string Value { get; }

    public static SecretKey Parse(string value) =>
        Follows(value)
            ? new SecretKey(value)
            : throw new InvalidInputException($"Secret key '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) =>
        value is [>= 'A' and <= 'Z', ..] && value.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_');
}
