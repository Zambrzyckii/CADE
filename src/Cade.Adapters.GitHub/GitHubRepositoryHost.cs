using System.Globalization;
using Cade.Application.Delivery;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubRepositoryHost : IRepositoryHost
{
    private readonly IOptions<GitHubOptions> _options;
    private readonly GitHubPullRequests _pullRequests;
    private readonly GitHubIdentities _identities;
    private readonly GitHubIssues _issues;
    private readonly GitHubIssueComments _comments;

    public GitHubRepositoryHost(IOptions<GitHubOptions> options)
    {
        var clients = new GitHubClients(options);
        _options = options;
        _pullRequests = new GitHubPullRequests(clients);
        _identities = new GitHubIdentities(clients);
        _issues = new GitHubIssues(clients, _identities);
        _comments = new GitHubIssueComments(clients, _identities);
    }

    public RemoteUrl CloneUrl(RepositoryId repository) =>
        RemoteUrl.Parse(string.Format(CultureInfo.InvariantCulture, _options.Value.CloneUrlTemplate, repository.ToString()));

    public RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets) =>
        new(CloneUrl(repository), new RemoteCredentials(repository.Owner, secrets.Get(GitHubSecretKeys.Token)));

    public Task<ExistingPullRequest?> FindOpenPullRequestAsync(
        RepositoryId repository, AgentBranch head, BranchName? baseBranch, SecretSet secrets, CancellationToken ct) =>
        _pullRequests.FindOpenPullRequestAsync(repository, head, baseBranch, secrets, ct);

    public Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct) =>
        _pullRequests.CreatePullRequestAsync(draft, secrets, ct);

    public Task UpdatePullRequestBodyAsync(
        RepositoryId repository, PullRequestNumber number, string body, SecretSet secrets, CancellationToken ct) =>
        _pullRequests.UpdatePullRequestBodyAsync(repository, number, body, secrets, ct);

    public Task<PullRequestSnapshot> PullRequestSnapshotAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct) =>
        _pullRequests.PullRequestSnapshotAsync(repository, number, secrets, ct);

    public Task<HostUser> IdentityAsync(SecretSet secrets, CancellationToken ct) =>
        _identities.IdentityAsync(secrets, ct);

    public Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, string label, HostUser creator, SecretSet secrets, CancellationToken ct) =>
        _issues.ListOpenIssuesAsync(repository, label, creator, secrets, ct);

    public Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct) =>
        _issues.ListOpenIssuesAsync(repository, secrets, ct);

    public Task<IssueSnapshot?> FindIssueAsync(
        RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct) =>
        _issues.FindIssueAsync(repository, number, secrets, ct);

    public Task<IReadOnlyList<IssueCommentSnapshot>> ListCommentsAsync(
        RepositoryId repository, IssueNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct) =>
        _comments.ListCommentsAsync(repository, number, since, secrets, ct);

    public Task<IReadOnlyList<ReviewSnapshot>> ListReviewsAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct) =>
        _pullRequests.ListReviewsAsync(repository, number, secrets, ct);

    public Task<IReadOnlyList<ReviewCommentSnapshot>> ListReviewCommentsAsync(
        RepositoryId repository, PullRequestNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct) =>
        _pullRequests.ListReviewCommentsAsync(repository, number, since, secrets, ct);

    public Task<long?> FindCommentAsync(
        RepositoryId repository, IssueNumber number, string marker, SecretSet secrets, CancellationToken ct) =>
        _comments.FindCommentAsync(repository, number, marker, secrets, ct);

    public Task<IssueNumber?> FindIssueByMarkerAsync(
        RepositoryId repository, string marker, SecretSet secrets, CancellationToken ct) =>
        _issues.FindIssueByMarkerAsync(repository, marker, secrets, ct);

    public Task<IssueNumber> CreateIssueAsync(
        RepositoryId repository, IssueDraft draft, SecretSet secrets, CancellationToken ct) =>
        _issues.CreateIssueAsync(repository, draft, secrets, ct);

    public Task CloseIssueAsync(
        RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct) =>
        _issues.CloseIssueAsync(repository, number, secrets, ct);

    public Task<long> CreateCommentAsync(
        RepositoryId repository, IssueNumber number, string body, SecretSet secrets, CancellationToken ct) =>
        _comments.CreateCommentAsync(repository, number, body, secrets, ct);

    public Task AddLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct) =>
        _issues.AddLabelsAsync(repository, number, labels, secrets, ct);

    public Task RemoveLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct) =>
        _issues.RemoveLabelsAsync(repository, number, labels, secrets, ct);
}
