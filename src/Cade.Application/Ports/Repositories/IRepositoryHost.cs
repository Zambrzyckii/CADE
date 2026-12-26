using Cade.Application.Delivery;
using Cade.Application.Outbox.Labels;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports.Repositories;

public interface IRepositoryHost
{
    RemoteUrl CloneUrl(RepositoryId repository);

    RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets);

    // A null baseBranch matches a pull request into any base branch.
    Task<ExistingPullRequest?> FindOpenPullRequestAsync(
        RepositoryId repository, AgentBranch head, BranchName? baseBranch, SecretSet secrets, CancellationToken ct);

    Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct);

    Task UpdatePullRequestBodyAsync(
        RepositoryId repository, PullRequestNumber number, string body, SecretSet secrets, CancellationToken ct);

    Task<PullRequestSnapshot> PullRequestSnapshotAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct);

    Task<HostUser> IdentityAsync(SecretSet secrets, CancellationToken ct);

    // Pull requests come back too, marked by IssueSnapshot.IsPullRequest.
    Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, string label, HostUser creator, SecretSet secrets, CancellationToken ct);

    // Pull requests come back too, marked by IssueSnapshot.IsPullRequest.
    Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(RepositoryId repository, SecretSet secrets, CancellationToken ct);

    // Null also for an issue that was deleted.
    Task<IssueSnapshot?> FindIssueAsync(RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct);

    Task<IssueNumber?> FindIssueByMarkerAsync(
        RepositoryId repository, string marker, SecretSet secrets, CancellationToken ct);

    Task<IssueNumber> CreateIssueAsync(RepositoryId repository, IssueDraft draft, SecretSet secrets, CancellationToken ct);

    // Closing a closed issue changes nothing.
    Task CloseIssueAsync(RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct);

    // since compares the update time of a comment, so an old comment that was edited comes back.
    Task<IReadOnlyList<IssueCommentSnapshot>> ListCommentsAsync(
        RepositoryId repository, IssueNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct);

    Task<IReadOnlyList<ReviewSnapshot>> ListReviewsAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct);

    /// <summary>
    /// since is inclusive and compares the creation time.
    /// <see cref="ListCommentsAsync"/> compares the update time.
    /// </summary>
    Task<IReadOnlyList<ReviewCommentSnapshot>> ListReviewCommentsAsync(
        RepositoryId repository, PullRequestNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct);

    Task<long?> FindCommentAsync(
        RepositoryId repository, IssueNumber number, string marker, SecretSet secrets, CancellationToken ct);

    Task<long> CreateCommentAsync(
        RepositoryId repository, IssueNumber number, string body, SecretSet secrets, CancellationToken ct);

    Task AddLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct);

    // A label that is not on the issue counts as removed.
    Task RemoveLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct);
}
