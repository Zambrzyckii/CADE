namespace Cade.Domain.Secrets;

public sealed record Secret
{
    public Secret(SecretKey key, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new ArgumentException($"The value of secret {key.Value} must not be empty.", nameof(value));
        }

        Key = key;
        Value = value;
    }

    public SecretKey Key { get; }

    public string Value { get; }

    public override string ToString() => $"{Key.Value}(***)";
}
