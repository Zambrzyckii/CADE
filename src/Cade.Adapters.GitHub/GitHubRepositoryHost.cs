using System.Collections.Concurrent;
using System.Globalization;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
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

    /// <summary>Every call shares this instance, because the Octokit list calls only read the options they get.</summary>
    private static readonly ApiOptions Paging = new() { PageSize = PageSize };

    private readonly ConcurrentDictionary<string, HostUser> _identities = new();

    public RemoteUrl CloneUrl(RepositoryId repository) =>
        RemoteUrl.Parse(string.Format(CultureInfo.InvariantCulture, options.Value.CloneUrlTemplate, repository.ToString()));

    public RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets) =>
        new(CloneUrl(repository), new RemoteCredentials(repository.Owner, secrets.Get(GitHubSecretKeys.Token)));

    public async Task<ExistingPullRequest?> FindOpenPullRequestAsync(
        RepositoryId repository, AgentBranch head, BranchName? baseBranch, SecretSet secrets, CancellationToken ct)
    {
        var existing = await OpenPullRequestsAsync(repository, head, baseBranch, secrets, ct);
        return existing.Count > 0
            ? new ExistingPullRequest(
                new PullRequestRef(existing[0].Number, new Uri(existing[0].HtmlUrl)), existing[0].Body ?? "")
            : null;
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

    public async Task<HostUser> IdentityAsync(SecretSet secrets, CancellationToken ct)
    {
        var token = secrets.Get(GitHubSecretKeys.Token).Value;
        if (_identities.TryGetValue(token, out var identity))
        {
            return identity;
        }

        var user = await GitHubCalls.Guard(() => ClientFor(secrets).User.Current().WaitAsync(ct), "the user of the token", ct);
        identity = new HostUser(user.Id, user.Login);
        _identities[token] = identity;
        return identity;
    }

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
                    Paging)
                .WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
        return comments
            .Select(comment => new IssueCommentSnapshot(
                comment.Id, new HostUser(comment.User.Id, comment.User.Login), comment.Body ?? "", comment.CreatedAt))
            .OrderBy(comment => comment.CreatedAt)
            .ToList();
    }

    public async Task<IReadOnlyList<ReviewSnapshot>> ListReviewsAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct)
    {
        var reviews = await GitHubCalls.Guard(
            () => ClientFor(secrets).PullRequest.Review
                .GetAll(repository.Owner, repository.Name, number.Value, Paging)
                .WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
        return reviews
            .Where(review => review.User is not null)
            .Select(review => new ReviewSnapshot(
                Id: review.Id,
                Author: new HostUser(review.User.Id, review.User.Login),
                Body: review.Body ?? "",
                State: ToReviewState(review.State.Value),
                SubmittedAt: review.SubmittedAt))
            .OrderBy(review => review.SubmittedAt)
            .ToList();
    }

    /// <summary>Reads every page and filters by since here, because Octokit takes no time on this call.</summary>
    public async Task<IReadOnlyList<ReviewCommentSnapshot>> ListReviewCommentsAsync(
        RepositoryId repository, PullRequestNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct)
    {
        var comments = await GitHubCalls.Guard(
            () => ClientFor(secrets).PullRequest.ReviewComment
                .GetAll(repository.Owner, repository.Name, number.Value, Paging)
                .WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
        return comments
            .Where(comment => comment.User is not null && comment.CreatedAt >= since)
            .Select(comment => new ReviewCommentSnapshot(
                Id: comment.Id,
                Author: new HostUser(comment.User.Id, comment.User.Login),
                Body: comment.Body ?? "",
                Path: comment.Path,
                CreatedAt: comment.CreatedAt))
            .OrderBy(comment => comment.CreatedAt)
            .ToList();
    }

    public async Task<long?> FindCommentAsync(
        RepositoryId repository, IssueNumber number, string marker, SecretSet secrets, CancellationToken ct)
    {
        var comments = await GitHubCalls.Guard(
            () => ClientFor(secrets).Issue.Comment
                .GetAllForIssue(repository.Owner, repository.Name, number.Value, Paging)
                .WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
        var ownId = await TokenUserIdAsync(secrets, ct);
        return comments
            .FirstOrDefault(comment =>
                comment.User?.Id == ownId && comment.Body?.Contains(marker, StringComparison.Ordinal) == true)
            ?.Id;
    }

    public async Task<IssueNumber?> FindIssueByMarkerAsync(
        RepositoryId repository, string marker, SecretSet secrets, CancellationToken ct)
    {
        var own = await IdentityAsync(secrets, ct);
        var request = IssuesOldestFirst(ItemStateFilter.All);
        request.Creator = own.Login;
        var issues = await IssuesAsync(repository, request, secrets, ct);
        return issues.FirstOrDefault(issue =>
            issue.PullRequest is null
            && issue.User?.Id == own.Id
            && issue.Body?.Contains(marker, StringComparison.Ordinal) == true) is { } found
            ? new IssueNumber(found.Number)
            : null;
    }

    public async Task<IssueNumber> CreateIssueAsync(
        RepositoryId repository, IssueDraft draft, SecretSet secrets, CancellationToken ct)
    {
        var issue = new NewIssue(draft.Title) { Body = draft.Body };
        foreach (var label in draft.Labels)
        {
            issue.Labels.Add(label);
        }

        var created = await GitHubCalls.Guard(
            () => ClientFor(secrets).Issue.Create(repository.Owner, repository.Name, issue).WaitAsync(ct),
            repository.ToString(),
            ct);
        return new IssueNumber(created.Number);
    }

    /// <summary>Repeats the milestone of the issue, because Octokit sends a null Milestone as null, which clears it.</summary>
    public async Task CloseIssueAsync(
        RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct)
    {
        await GitHubCalls.Guard(
            async () =>
            {
                var issues = ClientFor(secrets).Issue;
                var issue = await issues.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct);
                var update = new IssueUpdate { State = ItemState.Closed, Milestone = issue.Milestone?.Number };
                return await issues.Update(repository.Owner, repository.Name, number.Value, update).WaitAsync(ct);
            },
            Subject(repository, number.Value),
            ct);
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
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets, CancellationToken ct)
    {
        await GitHubCalls.Guard(
            () => ClientFor(secrets).Issue.Labels
                .AddToIssue(repository.Owner, repository.Name, number.Value, labels.Select(label => label.Value).ToArray())
                .WaitAsync(ct),
            Subject(repository, number.Value),
            ct);
    }

    /// <summary>
    /// Only a 404 counts as removed.
    /// A 410 is a refusal like any other.
    /// So <see cref="GitHubCalls.Guard{T}(Func{Task{T}}, string, T, CancellationToken)"/> does not fit.
    /// </summary>
    public async Task RemoveLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets, CancellationToken ct)
    {
        foreach (var label in labels)
        {
            await GitHubCalls.Guard(
                async () =>
                {
                    try
                    {
                        return await ClientFor(secrets).Issue.Labels
                            .RemoveFromIssue(repository.Owner, repository.Name, number.Value, label.Value)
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
    }

    private async Task<long> TokenUserIdAsync(SecretSet secrets, CancellationToken ct) => (await IdentityAsync(secrets, ct)).Id;

    private static IssueSnapshot ToSnapshot(Issue issue) =>
        new(
            Number: issue.Number,
            Title: issue.Title,
            Body: issue.Body ?? "",
            State: issue.State.Value == ItemState.Closed ? IssueState.Closed : IssueState.Open,
            Author: new HostUser(issue.User.Id, issue.User.Login),
            Labels: issue.Labels.Select(label => label.Name).ToList(),
            IsPullRequest: issue.PullRequest is not null);

    private static ReviewState ToReviewState(PullRequestReviewState state) => state switch
    {
        PullRequestReviewState.Approved => ReviewState.Approved,
        PullRequestReviewState.ChangesRequested => ReviewState.ChangesRequested,
        PullRequestReviewState.Commented => ReviewState.Commented,
        PullRequestReviewState.Dismissed => ReviewState.Dismissed,
        PullRequestReviewState.Pending => ReviewState.Pending,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
    };

    private static RepositoryIssueRequest IssuesOldestFirst(ItemStateFilter state) => new()
    {
        State = state,
        SortProperty = IssueSort.Created,
        SortDirection = SortDirection.Ascending
    };

    private Task<IReadOnlyList<Issue>> IssuesAsync(
        RepositoryId repository, RepositoryIssueRequest request, SecretSet secrets, CancellationToken ct) =>
        GitHubCalls.Guard(
            () => ClientFor(secrets).Issue
                .GetAllForRepository(repository.Owner, repository.Name, request, Paging)
                .WaitAsync(ct),
            repository.ToString(),
            ct);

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
                .GetAllForRepository(repository.Owner, repository.Name, request, Paging)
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
