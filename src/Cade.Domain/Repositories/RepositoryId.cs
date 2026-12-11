using Cade.Domain.Errors;

namespace Cade.Domain.Repositories;

public sealed record RepositoryId
{
    private RepositoryId(string owner, string name)
    {
        Owner = owner;
        Name = name;
    }

    public string Owner { get; }

    public string Name { get; }

    public static RepositoryId Parse(string value)
    {
        var parts = value.Split('/');
        if (parts.Length != 2 || !IsOwner(parts[0]) || !IsName(parts[1]))
        {
            throw new InvalidInputException($"Repository '{value}' must be written as <owner>/<name>.");
        }

        return new RepositoryId(parts[0], parts[1]);
    }

    public override string ToString() => $"{Owner}/{Name}";

    private static bool IsOwner(string owner) => owner.Length > 0 && owner.All(IsOwnerCharacter);

    private static bool IsName(string name) => name is not ("." or "..") && name.Length > 0 && name.All(IsNameCharacter);

    private static bool IsOwnerCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c == '-';

    private static bool IsNameCharacter(char c) => IsOwnerCharacter(c) || c is '_' or '.';
}
