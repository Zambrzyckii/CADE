using System.Globalization;

namespace Cade.Domain.Repositories.PullRequests;

public readonly record struct PullRequestNumber(int Value)
{
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
