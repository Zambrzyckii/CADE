using Cade.Application.Delivery.PullRequests;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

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
    // The newest issue that CADE filed to replace this one.
    public IssueNumber? ProposedSplit { get; init; }

    // True until the outbox has finished every create_issue action of the task.
    public bool ProposalPending { get; init; }
}
