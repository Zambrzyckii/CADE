using Cade.Application.Verification.Ladder;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;

namespace Cade.Application.Panel;

public abstract record WaitingItem(DateTimeOffset Since)
{
    /// <summary>Asked is null when no run of the current attempt holds a question.</summary>
    public sealed record Question(DateTimeOffset Since, TaskRow Task, AskedQuestion? Asked) : WaitingItem(Since);

    public sealed record Failure(
        DateTimeOffset Since, TaskRow Task, IReadOnlyList<RungResult> FailedRungs, IReadOnlyList<string> ReviewReasons)
        : WaitingItem(Since);

    /// <summary>Decision is null when the task has no open decision of its merge.</summary>
    public sealed record Merge(DateTimeOffset Since, TaskRow Task, OpenMergeDecision? Decision) : WaitingItem(Since);

    public sealed record Split(DateTimeOffset Since, TaskRow Task, IReadOnlyList<SplitChild> Children) : WaitingItem(Since);

    public sealed record HeldChange(DateTimeOffset Since, TaskRow Task) : WaitingItem(Since);

    /// <summary>Issue is null until the outbox has created it.</summary>
    public sealed record Finding(
        DateTimeOffset Since, FindingKey Key, RepositoryId Repository, string Text, string? Path, string? Evidence,
        string? Category, string? TriageReason, IssueNumber? Issue) : WaitingItem(Since);
}
