using System.Globalization;

namespace Cade.Domain.Repositories;

public readonly record struct CommentId(long Value)
{
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
