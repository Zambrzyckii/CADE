using Cade.Domain.Repositories;

namespace Cade.Application.Queue;

public abstract record AttemptStart
{
    // The pull request is read when the task is claimed, and only an open one is continued. retriedAfterFinish is true when an
    // explicit retry, by the owner's /retry or by cade retry, came after the pull request was merged or closed. A closed pull
    // request is then started afresh from the base branch.
    public static AttemptStart For(
        int? number, CommitId? lastPushed, string? request, PullRequestState? state, bool retriedAfterFinish)
    {
        if (number is not { } pullRequest || lastPushed is null || state is not { } known)
        {
            return new Fresh();
        }

        return known switch
        {
            PullRequestState.Open => new ContinuePullRequest(new PullRequestNumber(pullRequest), lastPushed, request ?? ""),
            PullRequestState.Merged => new Refused($"pull request #{pullRequest} was merged before CADE continued it"),
            PullRequestState.Closed when !retriedAfterFinish =>
                new Refused($"pull request #{pullRequest} was closed before CADE continued it"),
            PullRequestState.Closed => new Fresh(),
            _ => throw new ArgumentOutOfRangeException(nameof(state), known, "Unknown pull request state."),
        };
    }

    public sealed record Fresh : AttemptStart;

    public sealed record ContinuePullRequest(PullRequestNumber Number, CommitId LastPushed, string Request) : AttemptStart;

    public sealed record Refused(string Reason) : AttemptStart;
}
