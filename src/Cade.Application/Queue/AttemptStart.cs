using Cade.Application.Delivery;
using Cade.Domain.Repositories;

namespace Cade.Application.Queue;

public abstract record AttemptStart
{
    // The pull request is read when the task is claimed, and only an open one is continued. retriedAfterFinish is true when an
    // explicit retry, by the owner's /retry or by cade retry, came after the pull request was merged or closed. A closed pull
    // request is then started afresh from the base branch.
    public static AttemptStart For(
        PullRequestLink? link, CommitId? lastPushed, string? request, ContinuationSource source, bool retriedAfterFinish)
    {
        if (link is null || lastPushed is null)
        {
            return new Fresh();
        }

        return link.State switch
        {
            PullRequestState.Open => new ContinuePullRequest(link.Number, lastPushed, request, source),
            PullRequestState.Merged => new Refused($"pull request #{link.Number} was merged before CADE continued it"),
            PullRequestState.Closed when !retriedAfterFinish =>
                new Refused($"pull request #{link.Number} was closed before CADE continued it"),
            PullRequestState.Closed => new Fresh(),
            _ => throw new ArgumentOutOfRangeException(nameof(link), link.State, "Unknown pull request state."),
        };
    }

    public sealed record Fresh : AttemptStart;

    // For Owner the request is the owner's text, and it is null when no /fix and no /retry with text was applied to the task.
    // For ExternalReview it is the brief that the review round of this pull request recorded.
    public sealed record ContinuePullRequest(
        PullRequestNumber Number, CommitId LastPushed, string? Request, ContinuationSource Source) : AttemptStart;

    public sealed record Refused(string Reason) : AttemptStart;
}
