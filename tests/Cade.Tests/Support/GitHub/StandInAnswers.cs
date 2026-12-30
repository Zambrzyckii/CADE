using System.Globalization;

namespace Cade.Tests.Support.GitHub;

// The names of the properties are those of the API of GitHub.
internal static class StandInAnswers
{
    private const string OwnerLogin = "owner";
    private const string PageAddress = "https://example.invalid/" + StandInRepository.FullName;

    public static object User(long id) => new { id, login = LoginOf(id) };

    public static string LoginOf(long id) =>
        id == StandInRepository.Owner ? OwnerLogin : string.Create(CultureInfo.InvariantCulture, $"user-{id}");

    public static object Issue(StandInItem item) => new
    {
        number = item.Number,
        title = item.Title,
        body = item.Body,
        state = StateOf(item),
        user = User(StandInRepository.Owner),
        labels = LabelsOf(item),
        created_at = Time(item.CreatedAt),
        closed_at = Time(item.ClosedAt),
        pull_request = item.IsPullRequest ? new { html_url = PullRequestAddress(item) } : null,
    };

    public static object PullRequest(StandInItem item, string headCommit) => new
    {
        number = item.Number,
        title = item.Title,
        body = item.Body,
        state = StateOf(item),
        html_url = PullRequestAddress(item),
        user = User(StandInRepository.Owner),
        labels = LabelsOf(item),
        head = new { @ref = item.Branches?.Head, sha = headCommit },
        @base = new { @ref = item.Branches?.Base },
        merged = item.MergedAt is not null,
        merged_at = Time(item.MergedAt),
        closed_at = Time(item.ClosedAt),
        created_at = Time(item.CreatedAt),
    };

    public static object Comment(StandInComment comment) => new
    {
        id = comment.Id,
        body = comment.Body,
        user = User(comment.Author),
        created_at = Time(comment.CreatedAt),
        updated_at = Time(comment.CreatedAt),
    };

    public static IReadOnlyList<object> LabelsOf(StandInItem item) => [.. item.Labels.Select(name => new { name })];

    private static string StateOf(StandInItem item) => item.IsOpen ? "open" : "closed";

    private static string PullRequestAddress(StandInItem item) =>
        string.Create(CultureInfo.InvariantCulture, $"{PageAddress}/pull/{item.Number}");

    private static string? Time(DateTimeOffset? time) => time?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
}
