using Cade.Application.Outbox;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Octokit;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubIssueComments(GitHubClients clients, GitHubIdentities identities)
{
    public async Task<IReadOnlyList<IssueCommentSnapshot>> ListCommentsAsync(
        RepositoryId repository, IssueNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct)
    {
        var comments = await GitHubCalls.Guard(
            () => clients.For(secrets).Issue.Comment
                .GetAllForIssue(
                    repository.Owner,
                    repository.Name,
                    number.Value,
                    new IssueCommentRequest { Since = since },
                    GitHubClients.Paging)
                .WaitAsync(ct),
            GitHubCalls.Subject(repository, number.Value),
            ct);
        return comments
            .Select(comment => new IssueCommentSnapshot(
                comment.Id, new HostUser(comment.User.Id, comment.User.Login), comment.Body ?? "", comment.CreatedAt))
            .OrderBy(comment => comment.CreatedAt)
            .ToList();
    }

    public async Task<long?> FindCommentAsync(
        RepositoryId repository, IssueNumber number, string marker, SecretSet secrets, CancellationToken ct)
    {
        var comments = await GitHubCalls.Guard(
            () => clients.For(secrets).Issue.Comment
                .GetAllForIssue(repository.Owner, repository.Name, number.Value, GitHubClients.Paging)
                .WaitAsync(ct),
            GitHubCalls.Subject(repository, number.Value),
            ct);
        var ownId = await TokenUserIdAsync(secrets, ct);
        return comments
            .FirstOrDefault(comment =>
                comment.User?.Id == ownId && comment.Body?.Contains(marker, StringComparison.Ordinal) == true)
            ?.Id;
    }

    public async Task<long> CreateCommentAsync(
        RepositoryId repository, IssueNumber number, string body, SecretSet secrets, CancellationToken ct)
    {
        var created = await GitHubCalls.Guard(
            () => clients.For(secrets).Issue.Comment.Create(repository.Owner, repository.Name, number.Value, body).WaitAsync(ct),
            GitHubCalls.Subject(repository, number.Value),
            ct);
        return created.Id;
    }

    private async Task<long> TokenUserIdAsync(SecretSet secrets, CancellationToken ct) =>
        (await identities.IdentityAsync(secrets, ct)).Id;
}
