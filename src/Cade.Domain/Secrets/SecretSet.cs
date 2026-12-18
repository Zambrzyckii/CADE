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

    public string Redact(string text) =>
        SecretPatterns.Redact(All.OrderByDescending(secret => secret.Value.Length)
            .Aggregate(text, (redacted, secret) => redacted.Replace(secret.Value, RedactionMarker, StringComparison.Ordinal)));

    public override string ToString() => $"SecretSet({RedactionMarker})";
}
