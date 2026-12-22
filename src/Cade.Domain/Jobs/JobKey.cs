using System.Globalization;

namespace Cade.Domain.Jobs;

public readonly record struct JobKey(long Value)
{
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
