using Cade.Application.Outbox.Labels;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Octokit;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubIssues(GitHubClients clients, GitHubIdentities identities)
{
    public async Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, string label, HostUser creator, SecretSet secrets, CancellationToken ct)
    {
        var request = IssuesOldestFirst(ItemStateFilter.Open);
        request.Creator = creator.Login;
        request.Labels.Add(label);
        var issues = await IssuesAsync(repository, request, secrets, ct);
        return issues.Select(ToSnapshot).ToList();
    }

    public async Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct)
    {
        var issues = await IssuesAsync(repository, IssuesOldestFirst(ItemStateFilter.Open), secrets, ct);
        return issues.Where(issue => issue.User is not null).Select(ToSnapshot).ToList();
    }

    public Task<IssueSnapshot?> FindIssueAsync(
        RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct)
    {
        Func<Task<IssueSnapshot?>> read = async () =>
        {
            var issue = await clients.For(secrets).Issue.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct);
            return ToSnapshot(issue);
        };

        return GitHubCalls.Guard(read, GitHubCalls.Subject(repository, number.Value), missing: null, ct);
    }

    public async Task<IssueNumber?> FindIssueByMarkerAsync(
        RepositoryId repository, string marker, SecretSet secrets, CancellationToken ct)
    {
        var own = await identities.IdentityAsync(secrets, ct);
        var request = IssuesOldestFirst(ItemStateFilter.All);
        request.Creator = own.Login;
        var issues = await IssuesAsync(repository, request, secrets, ct);

        var found = issues.FirstOrDefault(issue => IsOwnIssueWithMarker(issue, own, marker));

        return found is null ? null : new IssueNumber(found.Number);
    }

    public async Task<IssueNumber> CreateIssueAsync(
        RepositoryId repository, IssueDraft draft, SecretSet secrets, CancellationToken ct)
    {
        var issue = new NewIssue(draft.Title) { Body = draft.Body };
        foreach (var label in draft.Labels)
        {
            issue.Labels.Add(label);
        }

        var create = () => clients.For(secrets).Issue.Create(repository.Owner, repository.Name, issue).WaitAsync(ct);
        var created = await GitHubCalls.Guard(create, repository.ToString(), ct);

        return new IssueNumber(created.Number);
    }

    // Repeats the milestone of the issue, because Octokit sends a null Milestone as null, which clears it.
    public async Task CloseIssueAsync(
        RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct)
    {
        var close = async () =>
        {
            var issues = clients.For(secrets).Issue;
            var issue = await issues.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct);
            var update = new IssueUpdate { State = ItemState.Closed, Milestone = issue.Milestone?.Number };
            return await issues.Update(repository.Owner, repository.Name, number.Value, update).WaitAsync(ct);
        };

        await GitHubCalls.Guard(close, GitHubCalls.Subject(repository, number.Value), ct);
    }

    public async Task AddLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets, CancellationToken ct)
    {
        var names = labels.Select(label => label.Value).ToArray();
        var add = () => clients.For(secrets).Issue.Labels
            .AddToIssue(repository.Owner, repository.Name, number.Value, names)
            .WaitAsync(ct);

        await GitHubCalls.Guard(add, GitHubCalls.Subject(repository, number.Value), ct);
    }

    /// <summary>
    /// Only a 404 counts as removed, and a 410 stays a refusal.
    /// So <see cref="GitHubCalls.Guard{T}(Func{Task{T}}, string, T, CancellationToken)"/> does not fit.
    /// </summary>
    public async Task RemoveLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets, CancellationToken ct)
    {
        foreach (var label in labels)
        {
            Func<Task<IReadOnlyList<Label>>> remove = async () =>
            {
                try
                {
                    return await clients.For(secrets).Issue.Labels
                        .RemoveFromIssue(repository.Owner, repository.Name, number.Value, label.Value)
                        .WaitAsync(ct);
                }
                catch (NotFoundException)
                {
                    return [];
                }
            };

            await GitHubCalls.Guard(remove, GitHubCalls.Subject(repository, number.Value), ct);
        }
    }

    private static bool IsOwnIssueWithMarker(Issue issue, HostUser own, string marker)
    {
        var isOwnIssue = issue.PullRequest is null && issue.User?.Id == own.Id;

        return isOwnIssue && issue.Body?.Contains(marker, StringComparison.Ordinal) == true;
    }

    private static IssueSnapshot ToSnapshot(Issue issue)
    {
        var state = issue.State.Value == ItemState.Closed ? IssueState.Closed : IssueState.Open;
        var author = new HostUser(issue.User.Id, issue.User.Login);
        var labels = issue.Labels.Select(label => label.Name).ToList();
        var isPullRequest = issue.PullRequest is not null;

        return new IssueSnapshot(
            Number: issue.Number,
            Title: issue.Title,
            Body: issue.Body ?? "",
            State: state,
            Author: author,
            Labels: labels,
            IsPullRequest: isPullRequest);
    }

    private static RepositoryIssueRequest IssuesOldestFirst(ItemStateFilter state) => new()
    {
        State = state,
        SortProperty = IssueSort.Created,
        SortDirection = SortDirection.Ascending
    };

    private Task<IReadOnlyList<Issue>> IssuesAsync(
        RepositoryId repository, RepositoryIssueRequest request, SecretSet secrets, CancellationToken ct)
    {
        var readAll = () => clients.For(secrets).Issue
            .GetAllForRepository(repository.Owner, repository.Name, request, GitHubClients.Paging)
            .WaitAsync(ct);

        return GitHubCalls.Guard(readAll, repository.ToString(), ct);
    }
}
