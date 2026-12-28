using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Octokit;

namespace Cade.Adapters.GitHub.Items;

internal sealed class GitHubItemLists(GitHubClients clients)
{
    public Task<IReadOnlyList<RepositoryItemSnapshot>> ListOpenItemsAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct) =>
        ItemsAsync(repository, ItemsOldestFirst(ItemStateFilter.Open), secrets, ct);

    public Task<IReadOnlyList<RepositoryItemSnapshot>> ListChangedItemsAsync(
        RepositoryId repository, DateTimeOffset since, SecretSet secrets, CancellationToken ct)
    {
        var request = ItemsOldestFirst(ItemStateFilter.All);
        request.Since = since;
        return ItemsAsync(repository, request, secrets, ct);
    }

    public async Task<IReadOnlyList<RepositoryItemSnapshot>> ListOpenPullRequestsAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct)
    {
        var request = new PullRequestRequest { State = ItemStateFilter.Open };
        var readAll = () => clients.For(secrets).PullRequest
            .GetAllForRepository(repository.Owner, repository.Name, request, GitHubClients.Paging)
            .WaitAsync(ct);
        var pullRequests = await GitHubCalls.Guard(readAll, repository.ToString(), ct);

        return [.. pullRequests.Select(GitHubItemSnapshots.Of)];
    }

    public Task<RepositoryItemSnapshot?> FindItemAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct)
    {
        var (repository, number) = item;
        Func<Task<RepositoryItemSnapshot?>> read = async () =>
        {
            var client = clients.For(secrets);
            var issue = await client.Issue.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct);
            if (!await GitHubItemAddress.IsAskedAsync(client.Repository, item, issue.Url, ct))
            {
                return null;
            }

            if (issue.PullRequest is null)
            {
                return GitHubItemSnapshots.Of(issue);
            }

            var pullRequest = await client.PullRequest.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct);
            return GitHubItemSnapshots.Of(pullRequest);
        };

        return GitHubCalls.Guard(read, GitHubCalls.Subject(repository, number.Value), missing: null, ct);
    }

    public async Task<IReadOnlyList<string>> ListLabelsAsync(RepositoryId repository, SecretSet secrets, CancellationToken ct)
    {
        var readAll = () => clients.For(secrets).Issue.Labels
            .GetAllForRepository(repository.Owner, repository.Name, GitHubClients.Paging)
            .WaitAsync(ct);
        var labels = await GitHubCalls.Guard(readAll, repository.ToString(), ct);

        return [.. labels.Select(label => label.Name)];
    }

    private static RepositoryIssueRequest ItemsOldestFirst(ItemStateFilter state) => new()
    {
        State = state,
        SortProperty = IssueSort.Created,
        SortDirection = SortDirection.Ascending
    };

    private async Task<IReadOnlyList<RepositoryItemSnapshot>> ItemsAsync(
        RepositoryId repository, RepositoryIssueRequest request, SecretSet secrets, CancellationToken ct)
    {
        var readAll = () => clients.For(secrets).Issue
            .GetAllForRepository(repository.Owner, repository.Name, request, GitHubClients.Paging)
            .WaitAsync(ct);
        var issues = await GitHubCalls.Guard(readAll, repository.ToString(), ct);

        return [.. issues.Select(GitHubItemSnapshots.Of)];
    }
}
