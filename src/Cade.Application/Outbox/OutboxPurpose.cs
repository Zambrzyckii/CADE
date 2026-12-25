using System.Globalization;
using Cade.Domain;

namespace Cade.Application.Outbox;

public sealed record OutboxPurpose
{
    private OutboxPurpose(string value) => Value = value;

    public string Value { get; }

    /// <summary>
    /// A text that breaks the grammar throws <see cref="ArgumentException"/> as a bug, because code builds every purpose.
    /// </summary>
    public static OutboxPurpose For(string kind, params IReadOnlyList<object> parts)
    {
        var text = string.Join('-', parts.Select(part => Convert.ToString(part, CultureInfo.InvariantCulture)).Prepend(kind));
        if (!Slug.Follows(text))
        {
            throw new ArgumentException($"Purpose '{text}' must be lowercase words joined by '-'.", nameof(kind));
        }

        return new OutboxPurpose(text);
    }

    public override string ToString() => Value;
}
