using Cade.Application.Intake.Commands;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Repositories.PullRequests;

namespace Cade.Panel.Api;

// A link is built from the repository and the number that Postgres holds, never from a text of an agent.
internal static class GitHubLinks
{
    public static string? IssueOf(RepositoryId repository, IssueNumber? issue) =>
        issue is { } number ? $"https://github.com/{repository.Value}/issues/{number.Value}" : null;

    public static string? PullRequestOf(RepositoryId repository, PullRequestNumber? pullRequest) =>
        pullRequest is { } number ? $"https://github.com/{repository.Value}/pull/{number.Value}" : null;

    public static string ItemOf(RepositoryId repository, RepositoryItemKind kind, IssueNumber number) =>
        kind == RepositoryItemKind.PullRequest
            ? PullRequestOf(repository, new PullRequestNumber(number.Value))!
            : IssueOf(repository, number)!;

    public static string ChangesOf(RepositoryId repository, IssueNumber number) =>
        $"{ItemOf(repository, RepositoryItemKind.PullRequest, number)}/files";

    public static string ItemCommentOf(RepositoryId repository, RepositoryItemKind kind, IssueNumber number, long comment) =>
        $"{ItemOf(repository, kind, number)}#issuecomment-{comment}";

    // A comment on a pull request has its address under pull, and every other comment under issues.
    public static string CommentOf(RepositoryId repository, OwnerCommandKind kind, IssueNumber number, long comment)
    {
        var page = kind == OwnerCommandKind.Fix ? "pull" : "issues";

        return $"https://github.com/{repository.Value}/{page}/{number.Value}#issuecomment-{comment}";
    }
}
