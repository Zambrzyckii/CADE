using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public abstract record StageResult
{
    // Moves the task to Next and writes the actions in the same transaction. Queued and Delivering have cases of their own,
    // so the constructor refuses them.
    public sealed record Transition(TaskState Next, string? Reason, IReadOnlyList<NewOutboxAction> Actions) : StageResult
    {
        public Transition(TaskState next, string? reason = null)
            : this(next, reason, [])
        {
        }

        public TaskState Next { get; } = Next is not (TaskState.Queued or TaskState.Delivering)
            ? Next
            : throw new ArgumentException(
                $"A stage result for {Next} is a Requeue or a Deliver, not a Transition.", nameof(Next));
    }

    // Queues the task again after the delay. A requeue that spends the last attempt sends the task to needs_human instead,
    // and one that spends no attempt raises max_attempt by one.
    public record Requeue(string Reason, TimeSpan Delay, bool SpendsAttempt) : StageResult;

    // Moves the task from gated to delivering with the delivery actions of the attempt.
    public sealed record Deliver : StageResult;

    // Records the split as an open approve_split decision and moves the task from running to awaiting_decision with the
    // reason and the actions, in one transaction.
    public sealed record Propose(SplitDecision Split, string Reason, IReadOnlyList<NewOutboxAction> Actions) : StageResult;

    // The run was cancelled. TaskPipeline spends no attempt for it only while the token of the attempt is cancelled.
    public sealed record Cancelled() : Requeue("attempt cancelled", TimeSpan.Zero, SpendsAttempt: false);
}
