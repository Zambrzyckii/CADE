using Cade.Domain.Errors;

namespace Cade.Domain.Repositories;

public sealed record RepositoryId
{
    private const string Rule = "it must be written as <owner>/<name>";

    private RepositoryId(string value) => Value = value;

    public string Value { get; }

    public string Owner => Value[..Value.IndexOf('/')];

    public string Name => Value[(Value.IndexOf('/') + 1)..];

    public static RepositoryId Parse(string value) =>
        Follows(value)
            ? new RepositoryId(value)
            : throw new InvalidInputException($"Repository '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => value.Split('/') is [var owner, var name] && IsOwner(owner) && IsName(name);

    private static bool IsOwner(string owner) => owner.Length > 0 && owner.All(IsOwnerCharacter);

    private static bool IsName(string name) => name is not ("." or "..") && name.Length > 0 && name.All(IsNameCharacter);

    private static bool IsOwnerCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c == '-';

    private static bool IsNameCharacter(char c) => IsOwnerCharacter(c) || c is '_' or '.';
}
