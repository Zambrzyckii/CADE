using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;

namespace Cade.Panel.Api;

/// <summary>A link is built from the repository and the number that Postgres holds, never from a text of an agent.</summary>
internal static class GitHubLinks
{
    public static string? IssueOf(RepositoryId repository, IssueNumber? issue) =>
        issue is { } number ? $"https://github.com/{repository.Value}/issues/{number.Value}" : null;

    public static string? PullRequestOf(RepositoryId repository, PullRequestNumber? pullRequest) =>
        pullRequest is { } number ? $"https://github.com/{repository.Value}/pull/{number.Value}" : null;
}
