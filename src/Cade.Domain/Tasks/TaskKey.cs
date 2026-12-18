using System.Globalization;

namespace Cade.Domain.Tasks;

public readonly record struct TaskKey(long Value)
{
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
