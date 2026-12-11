using Cade.Domain.Errors;

namespace Cade.Domain.Repositories;

public sealed record BranchName
{
    private BranchName(string value) => Value = value;

    public string Value { get; }

    public static BranchName Parse(string value) =>
        value.Length > 0 && !value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            ? new BranchName(value)
            : throw new InvalidInputException($"Branch '{value}' must be a name without whitespace or control characters.");

    public override string ToString() => Value;
}
