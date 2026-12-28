using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Octokit;

namespace Cade.Adapters.GitHub.Items;

internal static class GitHubItemSnapshots
{
    private const string OpenStateWord = "open";

    private static readonly HostUser Ghost = new(0, "ghost");

    public static RepositoryItemSnapshot Of(Issue issue)
    {
        var kind = issue.PullRequest is null ? RepositoryItemKind.Issue : RepositoryItemKind.PullRequest;

        return new RepositoryItemSnapshot(
            Number: new IssueNumber(issue.Number),
            Kind: kind,
            State: StateOf(issue.State, issue.PullRequest?.MergedAt),
            Title: issue.Title ?? "",
            Body: issue.Body ?? "",
            Author: AuthorOf(issue.User),
            Labels: NamesOf(issue.Labels),
            CreatedAt: issue.CreatedAt,
            ChangedAt: issue.UpdatedAt ?? issue.CreatedAt,
            ClosedAt: issue.ClosedAt,
            PullRequest: null);
    }

    public static RepositoryItemSnapshot Of(PullRequest pullRequest)
    {
        // Octokit types this time as never null, so a time that GitHub did not send reads as the default.
        var changedAt = pullRequest.UpdatedAt == default ? pullRequest.CreatedAt : pullRequest.UpdatedAt;

        return new RepositoryItemSnapshot(
            Number: new IssueNumber(pullRequest.Number),
            Kind: RepositoryItemKind.PullRequest,
            State: StateOf(pullRequest.State, pullRequest.MergedAt),
            Title: pullRequest.Title ?? "",
            Body: pullRequest.Body ?? "",
            Author: AuthorOf(pullRequest.User),
            Labels: NamesOf(pullRequest.Labels),
            CreatedAt: pullRequest.CreatedAt,
            ChangedAt: changedAt,
            ClosedAt: pullRequest.ClosedAt,
            PullRequest: DetailOf(pullRequest));
    }

    private static RepositoryItemState StateOf(StringEnum<ItemState> state, DateTimeOffset? mergedAt)
    {
        if (mergedAt is not null)
        {
            return RepositoryItemState.Merged;
        }

        return state.StringValue == OpenStateWord ? RepositoryItemState.Open : RepositoryItemState.Closed;
    }

    private static HostUser AuthorOf(User? user) => user is null ? Ghost : new HostUser(user.Id, user.Login);

    private static List<string> NamesOf(IReadOnlyList<Label>? labels) => [.. (labels ?? []).Select(label => label.Name)];

    private static PullRequestDetail? DetailOf(PullRequest pullRequest)
    {
        if (!CommitId.TryParse(pullRequest.Head?.Sha ?? "", out var head, out _))
        {
            return null;
        }

        return new PullRequestDetail(
            Head: head,
            HeadBranch: pullRequest.Head?.Ref ?? "",
            BaseBranch: pullRequest.Base?.Ref ?? "",
            IsDraft: pullRequest.Draft);
    }
}
