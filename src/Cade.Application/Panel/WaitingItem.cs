using Cade.Application.Verification.Ladder;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;

namespace Cade.Application.Panel;

// One thing that waits for the owner, and since when.
public abstract record WaitingItem(DateTimeOffset Since)
{
    // Asked is null when no run of the current attempt holds a question.
    public sealed record Question(DateTimeOffset Since, TaskRow Task, AskedQuestion? Asked) : WaitingItem(Since);

    public sealed record Failure(
        DateTimeOffset Since, TaskRow Task, IReadOnlyList<RungResult> FailedRungs, IReadOnlyList<string> ReviewReasons)
        : WaitingItem(Since);

    // Decision is null when the task has no open decision of its merge.
    public sealed record Merge(DateTimeOffset Since, TaskRow Task, OpenMergeDecision? Decision) : WaitingItem(Since);

    public sealed record Split(DateTimeOffset Since, TaskRow Task, IReadOnlyList<SplitChild> Children) : WaitingItem(Since);

    public sealed record HeldChange(DateTimeOffset Since, TaskRow Task) : WaitingItem(Since);

    // Issue is null until the outbox has created it.
    public sealed record Finding(
        DateTimeOffset Since, FindingKey Key, RepositoryId Repository, string Text, string? Path, string? Evidence,
        string? Category, string? TriageReason, IssueNumber? Issue) : WaitingItem(Since);
}
