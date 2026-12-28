using Cade.Application.Outbox.Labels;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.GitHub.Items;

internal sealed class GitHubItemHost : IItemHost
{
    private readonly GitHubItemLists _lists;
    private readonly GitHubCommitChecks _checks;
    private readonly GitHubItemWrites _writes;

    public GitHubItemHost(IOptions<GitHubOptions> options)
    {
        var clients = new GitHubClients(options);
        _lists = new GitHubItemLists(clients);
        _checks = new GitHubCommitChecks(clients);
        _writes = new GitHubItemWrites(clients);
    }

    public Task<IReadOnlyList<RepositoryItemSnapshot>> ListOpenItemsAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct) =>
        _lists.ListOpenItemsAsync(repository, secrets, ct);

    public Task<IReadOnlyList<RepositoryItemSnapshot>> ListChangedItemsAsync(
        RepositoryId repository, DateTimeOffset since, SecretSet secrets, CancellationToken ct) =>
        _lists.ListChangedItemsAsync(repository, since, secrets, ct);

    public Task<IReadOnlyList<RepositoryItemSnapshot>> ListOpenPullRequestsAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct) =>
        _lists.ListOpenPullRequestsAsync(repository, secrets, ct);

    public Task<RepositoryItemSnapshot?> FindItemAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct) =>
        _lists.FindItemAsync(item, secrets, ct);

    public Task<CommitChecksStatus> ChecksOfAsync(
        RepositoryId repository, CommitId commit, SecretSet secrets, CancellationToken ct) =>
        _checks.ChecksOfAsync(repository, commit, secrets, ct);

    public Task<IReadOnlyList<string>> ListLabelsAsync(RepositoryId repository, SecretSet secrets, CancellationToken ct) =>
        _lists.ListLabelsAsync(repository, secrets, ct);

    public Task MergePullRequestAsync(RepositoryItemId item, CommitId head, SecretSet secrets, CancellationToken ct) =>
        _writes.MergePullRequestAsync(item, head, secrets, ct);

    public Task ClosePullRequestAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct) =>
        _writes.ClosePullRequestAsync(item, secrets, ct);

    public Task AddOwnerLabelsAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct) =>
        _writes.AddOwnerLabelsAsync(item, labels, secrets, ct);

    public Task RemoveOwnerLabelsAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct) =>
        _writes.RemoveOwnerLabelsAsync(item, labels, secrets, ct);

    public Task AddStartLabelAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct) =>
        _writes.AddStartLabelAsync(item, secrets, ct);
}
