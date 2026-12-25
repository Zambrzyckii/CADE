using Cade.Application.Delivery;
using Cade.Domain.Repositories;

namespace Cade.Application.Queue;

public abstract record AttemptStart
{
    /// <summary>
    /// Only an open pull request is continued.
    /// retriedAfterFinish is true when an explicit retry, by /retry or by cade retry, came after the pull request finished.
    /// A closed pull request then starts afresh from the base branch.
    /// </summary>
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

    /// <summary>
    /// For Owner the request is the owner's text, and null when no /fix and no /retry with text was applied to the task.
    /// For ExternalReview it is the brief that the review round of this pull request recorded.
    /// </summary>
    public sealed record ContinuePullRequest(
        PullRequestNumber Number, CommitId LastPushed, string? Request, ContinuationSource Source) : AttemptStart;

    public sealed record Refused(string Reason) : AttemptStart;
}
