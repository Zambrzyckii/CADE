namespace Cade.Domain.Planning;

// DependsOn holds the 1-based positions of other children of the same split.
public sealed record SplitChild(IssueBody Body, IReadOnlyList<int> DependsOn);
