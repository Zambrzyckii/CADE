using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports;

// The failures of the host reach the caller as CADE exceptions. A rate limit, a 5xx answer, a host that cannot be
// reached and a call that timed out are a TransientException. A 401 or 403 is an UnavailableException. A 404, a 410
// and any other refusal are a StateChangedException, except where a member below says what it returns instead.
public interface IRepositoryHost
{
    RemoteUrl CloneUrl(RepositoryId repository);

    RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets);

    // The open pull request from the head, into baseBranch when one is given, or null.
    Task<ExistingPullRequest?> FindOpenPullRequestAsync(
        RepositoryId repository, AgentBranch head, BranchName? baseBranch, SecretSet secrets, CancellationToken ct);

    Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct);

    Task UpdatePullRequestBodyAsync(
        RepositoryId repository, PullRequestNumber number, string body, SecretSet secrets, CancellationToken ct);

    // Merged when GitHub says the pull request is merged, Closed when it is closed without a merge, else Open.
    Task<PullRequestSnapshot> PullRequestSnapshotAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct);

    // The account the token acts as. The host caches it per token. Two first calls at the same time may both read it,
    // which is harmless because the values are equal, and a failed read stores nothing.
    Task<HostUser> IdentityAsync(SecretSet secrets, CancellationToken ct);

    // The open issues with the label that the creator opened, every page, oldest first. Pull requests come back too,
    // marked by IsPullRequest.
    Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, string label, HostUser creator, SecretSet secrets, CancellationToken ct);

    // The open issues of the repository with any label from any account, every page, oldest first.
    // Pull requests come back too, marked by IsPullRequest.
    // An issue whose account no longer exists is left out.
    Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(RepositoryId repository, SecretSet secrets, CancellationToken ct);

    // Null when the host answers 404 or 410.
    Task<IssueSnapshot?> FindIssueAsync(RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct);

    // The first issue of the token's user whose body contains the marker, in any state and with any label, or null.
    // A pull request does not count.
    Task<IssueNumber?> FindIssueByMarkerAsync(
        RepositoryId repository, string marker, SecretSet secrets, CancellationToken ct);

    // Opens the issue with its labels and returns its number. Only CreateIssueHandler calls it.
    Task<IssueNumber> CreateIssueAsync(RepositoryId repository, IssueDraft draft, SecretSet secrets, CancellationToken ct);

    // Closes the issue. Closing a closed issue changes nothing.
    Task CloseIssueAsync(RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct);

    // The comments updated since the time, every page, ordered by creation time.
    Task<IReadOnlyList<IssueCommentSnapshot>> ListCommentsAsync(
        RepositoryId repository, IssueNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct);

    // Every review of the pull request, every page, ordered by submit time.
    // Body is "" when the host has none.
    // A review whose account no longer exists is left out.
    Task<IReadOnlyList<ReviewSnapshot>> ListReviewsAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct);

    // The inline review comments of the pull request created at or after the time, every page, ordered by creation time.
    // Body is "" when the host has none.
    // A comment whose account no longer exists is left out.
    Task<IReadOnlyList<ReviewCommentSnapshot>> ListReviewCommentsAsync(
        RepositoryId repository, PullRequestNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct);

    // The id of the first comment whose body contains the marker, or null.
    Task<long?> FindCommentAsync(
        RepositoryId repository, IssueNumber number, string marker, SecretSet secrets, CancellationToken ct);

    // Returns the id of the new comment.
    Task<long> CreateCommentAsync(
        RepositoryId repository, IssueNumber number, string body, SecretSet secrets, CancellationToken ct);

    Task AddLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct);

    // Removes the labels one at a time, in order. A label that is not on the issue counts as removed, so a 404 is success.
    Task RemoveLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct);
}
