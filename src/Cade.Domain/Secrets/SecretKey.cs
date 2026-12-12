using Cade.Domain.Errors;

namespace Cade.Domain.Secrets;

public sealed record SecretKey
{
    private SecretKey(string name) => Name = name;

    public string Name { get; }

    public static SecretKey Parse(string name) =>
        IsValid(name)
            ? new SecretKey(name)
            : throw new InvalidInputException(
                $"Secret key '{name}' must be uppercase ASCII letters, digits and '_', and start with a letter.");

    public override string ToString() => Name;

    private static bool IsValid(string name)
    {
        if (name.Length == 0 || name[0] is not (>= 'A' and <= 'Z'))
        {
            return false;
        }

        foreach (var c in name)
        {
            if (c is not (>= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))
            {
                return false;
            }
        }

        return true;
    }
}
