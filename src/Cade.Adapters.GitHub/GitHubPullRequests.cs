using Cade.Application.Outbox;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;
using Octokit;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubPullRequests(GitHubClients clients)
{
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
            () => clients.For(secrets).PullRequest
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
            () => clients.For(secrets).PullRequest
                .Update(repository.Owner, repository.Name, number.Value, new PullRequestUpdate { Body = body })
                .WaitAsync(ct),
            GitHubCalls.Subject(repository, number.Value),
            ct);
    }

    public async Task<PullRequestSnapshot> PullRequestSnapshotAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct)
    {
        var pullRequest = await GitHubCalls.Guard(
            () => clients.For(secrets).PullRequest.Get(repository.Owner, repository.Name, number.Value).WaitAsync(ct),
            GitHubCalls.Subject(repository, number.Value),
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

    public async Task<IReadOnlyList<ReviewSnapshot>> ListReviewsAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct)
    {
        var reviews = await GitHubCalls.Guard(
            () => clients.For(secrets).PullRequest.Review
                .GetAll(repository.Owner, repository.Name, number.Value, GitHubClients.Paging)
                .WaitAsync(ct),
            GitHubCalls.Subject(repository, number.Value),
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

    public async Task<IReadOnlyList<ReviewCommentSnapshot>> ListReviewCommentsAsync(
        RepositoryId repository, PullRequestNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct)
    {
        var comments = await GitHubCalls.Guard(
            () => clients.For(secrets).PullRequest.ReviewComment
                .GetAll(repository.Owner, repository.Name, number.Value, GitHubClients.Paging)
                .WaitAsync(ct),
            GitHubCalls.Subject(repository, number.Value),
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

    private static ReviewState ToReviewState(PullRequestReviewState state) => state switch
    {
        PullRequestReviewState.Approved => ReviewState.Approved,
        PullRequestReviewState.ChangesRequested => ReviewState.ChangesRequested,
        PullRequestReviewState.Commented => ReviewState.Commented,
        PullRequestReviewState.Dismissed => ReviewState.Dismissed,
        PullRequestReviewState.Pending => ReviewState.Pending,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
    };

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
            () => clients.For(secrets).PullRequest
                .GetAllForRepository(repository.Owner, repository.Name, request, GitHubClients.Paging)
                .WaitAsync(ct),
            repository.ToString(),
            ct);
    }
}
