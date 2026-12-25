namespace Cade.Domain.Secrets;

public sealed record SecretSet
{
    public const string RedactionMarker = "***";

    public SecretSet(IEnumerable<Secret> secrets)
    {
        var all = secrets.ToList();
        var repeated = all.GroupBy(secret => secret.Key).FirstOrDefault(group => group.Count() > 1);
        if (repeated is not null)
        {
            throw new ArgumentException($"Secret key {repeated.Key.Value} is registered more than once.", nameof(secrets));
        }

        All = all;
    }

    public static SecretSet Empty { get; } = new([]);

    public IReadOnlyList<Secret> All { get; }

    public Secret Get(SecretKey key) =>
        All.FirstOrDefault(secret => secret.Key == key)
        ?? throw new InvalidOperationException($"Secret {key.Value} was never registered.");

    /// <summary>
    /// Longest first, because a secret that contains another must be replaced before the shorter one breaks it apart.
    /// </summary>
    public string Redact(string text)
    {
        var longestFirst = All.OrderByDescending(secret => secret.Value.Length);
        var withoutKnown = longestFirst.Aggregate(
            text, (redacted, secret) => redacted.Replace(secret.Value, RedactionMarker, StringComparison.Ordinal));
        return SecretPatterns.Redact(withoutKnown);
    }

    public override string ToString() => $"SecretSet({RedactionMarker})";
}
