using System.Collections.Immutable;

namespace Cade.Tests.Support.GitHub;

public sealed record StandInItem(int Number, string Title, string Body, DateTimeOffset CreatedAt)
{
    public ImmutableList<string> Labels { get; init; } = [];

    public ImmutableList<StandInComment> Comments { get; init; } = [];

    public StandInBranches? Branches { get; init; }

    public DateTimeOffset? MergedAt { get; init; }

    public DateTimeOffset? ClosedAt { get; init; }

    public bool IsPullRequest => Branches is not null;

    public bool IsOpen => ClosedAt is null;
}
