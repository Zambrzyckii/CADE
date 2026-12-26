using Cade.Domain.Repositories;

namespace Cade.Application.Outbox.Issues;

public sealed record IssueTarget(int? IssueNumber, AgentBranch? PullRequestHead)
{
    public static IssueTarget Issue(int number) => new(number, null);

    public static IssueTarget PullRequestFor(AgentBranch head) => new(null, head);
}
