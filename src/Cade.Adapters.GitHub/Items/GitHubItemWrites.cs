using Cade.Application.Intake.Labels;
using Cade.Application.Outbox.Labels;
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

    public async Task AddOwnerLabelsAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct)
    {
        foreach (var label in labels)
        {
            await AddLabelAsync(item, label.Value, secrets, ct);
        }
    }

    public async Task RemoveOwnerLabelsAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct)
    {
        foreach (var label in labels)
        {
            await RemoveLabelAsync(item, label, secrets, ct);
        }

        await EnsureRemovedAsync(item, labels, secrets, ct);
    }

    public Task AddStartLabelAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct) =>
        AddLabelAsync(item, AgentLabels.Start, secrets, ct);

    private async Task AddLabelAsync(RepositoryItemId item, string name, SecretSet secrets, CancellationToken ct)
    {
        var (repository, number) = item;
        var add = () => clients.For(secrets).Issue.Labels
            .AddToIssue(repository.Owner, repository.Name, number.Value, [name])
            .WaitAsync(ct);

        await GitHubCalls.Guard(add, GitHubCalls.Subject(repository, number.Value), ct);
    }

    private async Task RemoveLabelAsync(RepositoryItemId item, OwnerLabel label, SecretSet secrets, CancellationToken ct)
    {
        var (repository, number) = item;
        var name = Uri.EscapeDataString(label.Value);
        Func<Task<IReadOnlyList<Label>>> remove = async () =>
        {
            try
            {
                return await clients.For(secrets).Issue.Labels
                    .RemoveFromIssue(repository.Owner, repository.Name, number.Value, name)
                    .WaitAsync(ct);
            }
            catch (NotFoundException)
            {
                return [];
            }
        };

        await GitHubCalls.Guard(remove, GitHubCalls.Subject(repository, number.Value), ct);
    }

    private async Task EnsureRemovedAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct)
    {
        var (repository, number) = item;
        var subject = GitHubCalls.Subject(repository, number.Value);
        var read = () => clients.For(secrets).Issue.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct);
        var issue = await GitHubCalls.Guard(read, subject, ct);

        var left = GitHubItemSnapshots.Of(issue).Labels;
        var kept = labels.FirstOrDefault(label => left.Contains(label.Value, StringComparer.OrdinalIgnoreCase));
        if (kept is not null)
        {
            throw new StateChangedException($"GitHub kept the label '{kept}' on {subject}.");
        }
    }
}
