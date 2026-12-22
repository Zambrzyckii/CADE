using System.Globalization;

namespace Cade.Domain.Findings;

public readonly record struct FindingKey(long Value)
{
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
