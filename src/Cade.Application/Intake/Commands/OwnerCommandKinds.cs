using Cade.Application.Delivery.PullRequests;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Intake.Commands;

public static class OwnerCommandKinds
{
    // The issue or the pull request whose comments a task in this state reads. Null when it reads none.
    public static IssueNumber? ListeningNumber(TaskState state, IssueNumber issue, PullRequestLink? pullRequest) => state switch
    {
        TaskState.AwaitingAnswer or TaskState.NeedsHuman or TaskState.AwaitingDecision => issue,
        TaskState.Delivered when pullRequest is { State: PullRequestState.Open } link => IssueNumber.Of(link.Number),
        _ => null,
    };

    public static bool Takes(OwnerCommandKind kind, TaskState state, bool pullRequestOpen, bool splitOpen) => kind switch
    {
        OwnerCommandKind.Answer => state == TaskState.AwaitingAnswer,
        OwnerCommandKind.Retry => state == TaskState.NeedsHuman,
        OwnerCommandKind.Fix => state == TaskState.Delivered && pullRequestOpen,
        OwnerCommandKind.Approve or OwnerCommandKind.Reject => state == TaskState.AwaitingDecision && splitOpen,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
