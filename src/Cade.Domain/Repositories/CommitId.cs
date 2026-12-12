using Cade.Domain.Errors;

namespace Cade.Domain.Repositories;

public sealed record CommitId
{
    private const int Length = 40;

    private CommitId(string value) => Value = value;

    public string Value { get; }

    public static CommitId Parse(string value) =>
        value.Length == Length && value.All(char.IsAsciiHexDigitLower)
            ? new CommitId(value)
            : throw new InvalidInputException($"Commit id '{value}' must be {Length} lowercase hexadecimal characters.");

    public override string ToString() => Value;
}
