using Cade.Domain.Repositories;

namespace Cade.Application.Queue;

// RetriedAfterFinish is true when an explicit retry, by the owner's /retry or by cade retry, came after the pull request was
// merged or closed. A closed pull request is then started afresh from the base branch.
public sealed record ContinuedPullRequest(
    int Number, CommitId LastPushed, string Request, PullRequestStatus State, bool RetriedAfterFinish);
