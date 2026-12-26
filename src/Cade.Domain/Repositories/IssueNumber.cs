using System.Globalization;
using Cade.Domain.Repositories.PullRequests;

namespace Cade.Domain.Repositories;

public readonly record struct IssueNumber(int Value)
{
    // GitHub numbers issues and pull requests in one space, so a pull request is also the issue of its number.
    public static IssueNumber Of(PullRequestNumber number) => new(number.Value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
