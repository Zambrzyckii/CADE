using Cade.Domain.Errors;

namespace Cade.Domain.Repositories;

public sealed record CommitId
{
    private const int Length = 40;

    private static readonly string Rule = $"it must be {Length} lowercase hexadecimal characters";

    private CommitId(string value) => Value = value;

    public string Value { get; }

    public static CommitId Parse(string value) =>
        Follows(value)
            ? new CommitId(value)
            : throw new InvalidInputException($"Commit id '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => value.Length == Length && value.All(char.IsAsciiHexDigitLower);
}
