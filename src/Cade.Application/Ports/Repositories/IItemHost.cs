using Cade.Application.Outbox.Labels;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports.Repositories;

public interface IItemHost
{
    // Issues and pull requests together. A pull request comes without its detail.
    Task<IReadOnlyList<RepositoryItemSnapshot>> ListOpenItemsAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct);

    // Every item that changed at or after the given time, open or not. A pull request comes without its detail.
    Task<IReadOnlyList<RepositoryItemSnapshot>> ListChangedItemsAsync(
        RepositoryId repository, DateTimeOffset since, SecretSet secrets, CancellationToken ct);

    Task<IReadOnlyList<RepositoryItemSnapshot>> ListOpenPullRequestsAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct);

    // Null when the host has no such item.
    Task<RepositoryItemSnapshot?> FindItemAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct);

    // Throws UnavailableException when the checks cannot all be read.
    Task<CommitChecksStatus> ChecksOfAsync(RepositoryId repository, CommitId commit, SecretSet secrets, CancellationToken ct);

    Task<IReadOnlyList<string>> ListLabelsAsync(RepositoryId repository, SecretSet secrets, CancellationToken ct);

    // Merges with a merge commit, and only while the head is the given commit.
    Task MergePullRequestAsync(RepositoryItemId item, CommitId head, SecretSet secrets, CancellationToken ct);

    Task ClosePullRequestAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct);

    Task AddOwnerLabelsAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct);

    Task RemoveOwnerLabelsAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct);

    // The one way the label agent reaches an issue that exists.
    Task AddStartLabelAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct);
}
