namespace Cade.Domain.Planning;

/// <summary>DependsOn holds the 1-based positions of other children of the same split.</summary>
public sealed record SplitChild(IssueBody Body, IReadOnlyList<int> DependsOn);
