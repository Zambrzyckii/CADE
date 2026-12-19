namespace Cade.Domain.Issues;

// Body is "" when the host has none. IsPullRequest is true for a pull request, which the issues API also returns.
public sealed record IssueSnapshot(
    int Number, string Title, string Body, IssueState State, HostUser Author, IReadOnlyList<string> Labels, bool IsPullRequest);
