using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Adapters.GitHub.Items;

internal sealed class GitHubCommitChecks(GitHubClients clients)
{
    private readonly GitHubClients _clients = clients;

    public Task<CommitChecksStatus> ChecksOfAsync(
        RepositoryId repository, CommitId commit, SecretSet secrets, CancellationToken ct) =>
        throw new NotSupportedException("The checks of a commit are not read yet.");
}
