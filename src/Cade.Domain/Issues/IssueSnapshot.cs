namespace Cade.Domain.Issues;

/// <summary>IsPullRequest is true for a pull request, which the issues API also returns.</summary>
public sealed record IssueSnapshot(
    int Number, string Title, string Body, IssueState State, HostUser Author, IReadOnlyList<string> Labels, bool IsPullRequest);
