using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Octokit;

namespace Cade.Adapters.GitHub.Items;

internal sealed class GitHubItemWrites(GitHubClients clients)
{
    public async Task MergePullRequestAsync(RepositoryItemId item, CommitId head, SecretSet secrets, CancellationToken ct)
    {
        var (repository, number) = item;
        var request = new MergePullRequest { Sha = head.Value, MergeMethod = PullRequestMergeMethod.Merge };
        var merge = () => clients.For(secrets).PullRequest
            .Merge(repository.Owner, repository.Name, number.Value, request)
            .WaitAsync(ct);
        var answer = await GitHubCalls.Guard(merge, GitHubCalls.Subject(repository, number.Value), ct);

        if (!answer.Merged)
        {
            throw new StateChangedException(answer.Message);
        }
    }

    public async Task ClosePullRequestAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct)
    {
        var (repository, number) = item;
        var changes = new PullRequestUpdate { State = ItemState.Closed };
        var close = () => clients.For(secrets).PullRequest
            .Update(repository.Owner, repository.Name, number.Value, changes)
            .WaitAsync(ct);

        await GitHubCalls.Guard(close, GitHubCalls.Subject(repository, number.Value), ct);
    }
}
