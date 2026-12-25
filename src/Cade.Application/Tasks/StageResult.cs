using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Tasks;

public abstract record StageResult
{
    /// <summary>
    /// Refuses <see cref="TaskState.Queued"/> and <see cref="TaskState.Delivering"/>, which have cases of their own.
    /// </summary>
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

    /// <summary>
    /// A requeue that spends the last attempt sends the task to needs_human instead.
    /// One that spends no attempt raises the attempt limit of the task by one.
    /// </summary>
    public record Requeue(string Reason, TimeSpan Delay, bool SpendsAttempt) : StageResult;

    public sealed record Deliver : StageResult;

    public sealed record Propose(SplitDecision Split, string Reason, IReadOnlyList<NewOutboxAction> Actions) : StageResult;

    /// <summary>
    /// SpendsAttempt is honoured only while the token of the attempt is cancelled.
    /// Otherwise the attempt is spent, so that a stage cannot return this case to retry for free.
    /// </summary>
    public sealed record Cancelled() : Requeue("attempt cancelled", TimeSpan.Zero, SpendsAttempt: false);
}
