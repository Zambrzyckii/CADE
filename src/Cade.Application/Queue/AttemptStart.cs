using Cade.Application.Delivery;
using Cade.Domain.Repositories;

namespace Cade.Application.Queue;

public abstract record AttemptStart
{
    /// <summary>retriedAfterFinish is true when an explicit retry came after the pull request was merged or closed.</summary>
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
    /// Request is null for <see cref="ContinuationSource.Owner"/> when no /fix and no /retry with text was applied.
    /// For <see cref="ContinuationSource.ExternalReview"/> it is the brief that the review round of this pull request recorded.
    /// </summary>
    public sealed record ContinuePullRequest(
        PullRequestNumber Number, CommitId LastPushed, string? Request, ContinuationSource Source) : AttemptStart;

    public sealed record Refused(string Reason) : AttemptStart;
}
