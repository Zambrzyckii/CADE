using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

public sealed record IssueTask(
    TaskKey Key,
    TaskId Id,
    IssueKey IssueKey,
    IssueNumber Issue,
    TaskState State,
    int Attempt,
    DateTimeOffset StateSince,
    string? StateReason,
    PullRequestLink? PullRequest,
    bool FailureReported)
{
    // The newest issue that CADE filed to replace this one, or null.
    public IssueNumber? ProposedSplit { get; init; }

    // True while the outbox has not finished a create_issue action of the task.
    public bool ProposalPending { get; init; }
}
