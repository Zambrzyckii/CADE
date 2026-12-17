using Cade.Domain.Errors;

namespace Cade.Domain.Repositories;

public sealed record BranchName
{
    private const string Rule = "it must be a name without whitespace or control characters";

    private BranchName(string value) => Value = value;

    public string Value { get; }

    public static BranchName Parse(string value) =>
        Follows(value)
            ? new BranchName(value)
            : throw new InvalidInputException($"Branch '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => value.Length > 0 && !value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));
}
