using System.Collections.Concurrent;
using System.Globalization;
using Cade.Application.Delivery;
using Cade.Application.Ports;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;
using Octokit;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubRepositoryHost(IOptions<GitHubOptions> options) : IRepositoryHost
{
    private const int PageSize = 100;

    private readonly ConcurrentDictionary<string, long> _tokenUserIds = new();

    public RemoteUrl CloneUrl(RepositoryId repository) =>
        RemoteUrl.Parse(string.Format(CultureInfo.InvariantCulture, options.Value.CloneUrlTemplate, repository.ToString()));

    public RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets) =>
        new(CloneUrl(repository), new RemoteCredentials(repository.Owner, secrets.Get(GitHubSecretKeys.Token)));

    public async Task<ExistingPullRequest?> FindOpenPullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        var existing = await OpenPullRequestsAsync(draft.Repository, draft.Head, draft.Base, secrets, ct);
        return existing.Count > 0
            ? new ExistingPullRequest(new PullRequestRef(existing[0].Number, new Uri(existing[0].HtmlUrl)), existing[0].Body ?? "")
            : null;
    }

    public async Task<int?> FindOpenPullRequestNumberAsync(
        RepositoryId repository, AgentBranch head, SecretSet secrets, CancellationToken ct)
    {
        var existing = await OpenPullRequestsAsync(repository, head, null, secrets, ct);
        return existing.Count > 0 ? existing[0].Number : null;
    }

    public async Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        var created = await GitHubCalls.Guard(
            () => ClientFor(secrets).PullRequest
                .Create(
                    draft.Repository.Owner,
                    draft.Repository.Name,
                    new NewPullRequest(draft.Title.Value, draft.Head.Value, draft.Base.Value) { Body = draft.Body })
                .WaitAsync(ct),
            draft.Repository.ToString(),
            ct);
        return new PullRequestRef(created.Number, new Uri(created.HtmlUrl));
    }

    public async Task UpdatePullRequestBodyAsync(
        RepositoryId repository, PullRequestNumber number, string body, SecretSet secrets, CancellationToken ct)
    {
        await GitHubCalls.Guard(
            () => ClientFor(secrets).PullRequest
                .Update(repository.Owner, repository.Name, number.Value, new PullRequestUpdate { Body = body })
                .WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
    }

    public async Task<PullRequestSnapshot> PullRequestSnapshotAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct)
    {
        var pullRequest = await GitHubCalls.Guard(
            () => ClientFor(secrets).PullRequest.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
        var head = CommitId.Parse(pullRequest.Head.Sha);
        var labels = (pullRequest.Labels ?? []).Select(label => label.Name).ToList();
        if (pullRequest.Merged)
        {
            return new PullRequestSnapshot(PullRequestState.Merged, head, pullRequest.MergedAt) { Labels = labels };
        }

        return pullRequest.State.Value == ItemState.Closed
            ? new PullRequestSnapshot(PullRequestState.Closed, head, pullRequest.ClosedAt) { Labels = labels }
            : new PullRequestSnapshot(PullRequestState.Open, head, null) { Labels = labels };
    }

    public async Task<HostUser> TokenUserAsync(SecretSet secrets, CancellationToken ct)
    {
        var user = await GitHubCalls.Guard(() => ClientFor(secrets).User.Current().WaitAsync(ct), "the user of the token", ct);
        return new HostUser(user.Id, user.Login);
    }

    public async Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, string label, HostUser creator, SecretSet secrets, CancellationToken ct)
    {
        var request = new RepositoryIssueRequest
        {
            State = ItemStateFilter.Open,
            Creator = creator.Login,
            SortProperty = IssueSort.Created,
            SortDirection = SortDirection.Ascending
        };
        request.Labels.Add(label);
        var issues = await GitHubCalls.Guard(
            () => ClientFor(secrets).Issue
                .GetAllForRepository(repository.Owner, repository.Name, request, new ApiOptions { PageSize = PageSize })
                .WaitAsync(ct),
            repository.ToString(),
            ct);
        return issues.Select(ToSnapshot).ToList();
    }

    public Task<IssueSnapshot?> FindIssueAsync(
        RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct) =>
        GitHubCalls.Guard<IssueSnapshot?>(
            async () => ToSnapshot(
                await ClientFor(secrets).Issue.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct)),
            Subject(repository, number.Value),
            missing: null,
            ct);

    public async Task<IReadOnlyList<IssueCommentSnapshot>> ListCommentsAsync(
        RepositoryId repository, IssueNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct)
    {
        var comments = await GitHubCalls.Guard(
            () => ClientFor(secrets).Issue.Comment
                .GetAllForIssue(
                    repository.Owner,
                    repository.Name,
                    number.Value,
                    new IssueCommentRequest { Since = since },
                    new ApiOptions { PageSize = PageSize })
                .WaitAsync(ct),
            Subject(repository, number.Value),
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
            () => ClientFor(secrets).Issue.Comment
                .GetAllForIssue(repository.Owner, repository.Name, number.Value, new ApiOptions { PageSize = PageSize })
                .WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
        var ownId = await TokenUserIdAsync(secrets, ct);
        return comments
            .FirstOrDefault(comment => comment.User?.Id == ownId && comment.Body?.Contains(marker, StringComparison.Ordinal) == true)
            ?.Id;
    }

    public async Task<long> CreateCommentAsync(
        RepositoryId repository, IssueNumber number, string body, SecretSet secrets, CancellationToken ct)
    {
        var created = await GitHubCalls.Guard(
            () => ClientFor(secrets).Issue.Comment.Create(repository.Owner, repository.Name, number.Value, body).WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
        return created.Id;
    }

    public async Task AddLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<string> labels, SecretSet secrets, CancellationToken ct)
    {
        await GitHubCalls.Guard(
            () => ClientFor(secrets).Issue.Labels
                .AddToIssue(repository.Owner, repository.Name, number.Value, labels.ToArray())
                .WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
    }

    // Only a 404 counts as removed. A 410 is a refusal like any other, so the lookup overload of the guard does not fit.
    public async Task RemoveLabelAsync(
        RepositoryId repository, IssueNumber number, string label, SecretSet secrets, CancellationToken ct)
    {
        await GitHubCalls.Guard(
            async () =>
            {
                try
                {
                    return await ClientFor(secrets).Issue.Labels
                        .RemoveFromIssue(repository.Owner, repository.Name, number.Value, label)
                        .WaitAsync(ct);
                }
                catch (NotFoundException)
                {
                    return [];
                }
            },
            Subject(repository, number.Value),
            ct);
    }

    private async Task<long> TokenUserIdAsync(SecretSet secrets, CancellationToken ct)
    {
        var token = secrets.Get(GitHubSecretKeys.Token).Value;
        if (_tokenUserIds.TryGetValue(token, out var id))
        {
            return id;
        }

        id = (await TokenUserAsync(secrets, ct)).Id;
        _tokenUserIds[token] = id;
        return id;
    }

    private static IssueSnapshot ToSnapshot(Issue issue) =>
        new(
            issue.Number,
            issue.Title,
            issue.Body ?? "",
            issue.State.Value == ItemState.Closed ? IssueState.Closed : IssueState.Open,
            new HostUser(issue.User.Id, issue.User.Login),
            issue.Labels.Select(label => label.Name).ToList(),
            issue.PullRequest is not null);

    private async Task<IReadOnlyList<PullRequest>> OpenPullRequestsAsync(
        RepositoryId repository, AgentBranch head, BranchName? baseBranch, SecretSet secrets, CancellationToken ct)
    {
        var request = new PullRequestRequest
        {
            State = ItemStateFilter.Open,
            Head = $"{repository.Owner}:{head}",
            Base = baseBranch?.Value
        };
        return await GitHubCalls.Guard(
            () => ClientFor(secrets).PullRequest
                .GetAllForRepository(repository.Owner, repository.Name, request, new ApiOptions { PageSize = PageSize })
                .WaitAsync(ct),
            repository.ToString(),
            ct);
    }

    private GitHubClient ClientFor(SecretSet secrets) =>
        new(new ProductHeaderValue("cade"), new Uri(options.Value.ApiBaseUrl))
        {
            Credentials = new Credentials(secrets.Get(GitHubSecretKeys.Token).Value)
        };

    private static string Subject(RepositoryId repository, int number) => $"{repository}#{number}";
}
