using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports;

/// <summary>
/// The failures of the host reach the caller as CADE exceptions.
/// A rate limit, a 5xx answer, a host that cannot be reached and a call that timed out are a TransientException.
/// A 401 or 403 is an UnavailableException.
/// A 404, a 410 and any other refusal are a StateChangedException, except where a member says what it returns instead.
/// </summary>
public interface IRepositoryHost
{
    RemoteUrl CloneUrl(RepositoryId repository);

    RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets);

    /// <summary>Null when no pull request from the head is open, into baseBranch when one is given.</summary>
    Task<ExistingPullRequest?> FindOpenPullRequestAsync(
        RepositoryId repository, AgentBranch head, BranchName? baseBranch, SecretSet secrets, CancellationToken ct);

    Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct);

    Task UpdatePullRequestBodyAsync(
        RepositoryId repository, PullRequestNumber number, string body, SecretSet secrets, CancellationToken ct);

    /// <summary>Closed is a pull request that was closed without a merge.</summary>
    Task<PullRequestSnapshot> PullRequestSnapshotAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct);

    /// <summary>The account the token acts as, cached per token. A failed read caches nothing.</summary>
    Task<HostUser> IdentityAsync(SecretSet secrets, CancellationToken ct);

    /// <summary>
    /// Every open issue with the label that the creator opened, oldest first.
    /// Pull requests come back too, marked by IsPullRequest.
    /// </summary>
    Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, string label, HostUser creator, SecretSet secrets, CancellationToken ct);

    /// <summary>
    /// Every open issue of the repository, with any label and from any account, oldest first.
    /// Pull requests come back too, marked by IsPullRequest.
    /// An issue whose account no longer exists is left out.
    /// </summary>
    Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(RepositoryId repository, SecretSet secrets, CancellationToken ct);

    /// <summary>Null when the host answers 404 or 410.</summary>
    Task<IssueSnapshot?> FindIssueAsync(RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct);

    /// <summary>
    /// The first issue of the user of the token whose body contains the marker, in any state and with any label, or null.
    /// A pull request does not count.
    /// </summary>
    Task<IssueNumber?> FindIssueByMarkerAsync(
        RepositoryId repository, string marker, SecretSet secrets, CancellationToken ct);

    Task<IssueNumber> CreateIssueAsync(RepositoryId repository, IssueDraft draft, SecretSet secrets, CancellationToken ct);

    /// <summary>Closing a closed issue changes nothing.</summary>
    Task CloseIssueAsync(RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct);

    /// <summary>Every comment that was updated since the time, ordered by creation time.</summary>
    Task<IReadOnlyList<IssueCommentSnapshot>> ListCommentsAsync(
        RepositoryId repository, IssueNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct);

    /// <summary>
    /// Every review of the pull request, ordered by submit time.
    /// Body is empty when the host has none.
    /// A review whose account no longer exists is left out.
    /// </summary>
    Task<IReadOnlyList<ReviewSnapshot>> ListReviewsAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct);

    /// <summary>
    /// Every inline review comment of the pull request created at or after the time, ordered by creation time.
    /// Body is empty when the host has none.
    /// A comment whose account no longer exists is left out.
    /// </summary>
    Task<IReadOnlyList<ReviewCommentSnapshot>> ListReviewCommentsAsync(
        RepositoryId repository, PullRequestNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct);

    /// <summary>The id of the first comment whose body contains the marker, or null.</summary>
    Task<long?> FindCommentAsync(
        RepositoryId repository, IssueNumber number, string marker, SecretSet secrets, CancellationToken ct);

    /// <summary>Returns the id of the new comment.</summary>
    Task<long> CreateCommentAsync(
        RepositoryId repository, IssueNumber number, string body, SecretSet secrets, CancellationToken ct);

    Task AddLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct);

    /// <summary>Removes the labels one at a time, in order. A label that is not on the issue counts as removed.</summary>
    Task RemoveLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct);
}
