namespace Cade.Domain.Issues;

public sealed record IssueSnapshot(
    int Number, string Title, string Body, IssueState State, HostUser Author, IReadOnlyList<string> Labels, bool IsPullRequest);
