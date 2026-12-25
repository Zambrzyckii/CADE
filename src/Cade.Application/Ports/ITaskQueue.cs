using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface ITaskQueue
{
    /// <summary>
    /// Adds the task with its parent and its dependencies in one transaction.
    /// A task that already exists for the same source and external id comes back with Created false, and nothing is written.
    /// The same transaction records the issue of an issue task when it is missing and links it to the task.
    /// Throws InvalidInputException and adds nothing when a dependency or the parent is unknown.
    /// Throws InvalidInputException and adds nothing when a feature depends on no spec task.
    /// Throws InvalidInputException and adds nothing when the issue belongs to another task.
    /// Throws InvalidInputException when the id of a file task is one that IssueTaskIds reserves for issue tasks.
    /// Throws InvalidInputException when another issue or file already holds the id of the task.
    /// </summary>
    Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct);

    /// <summary>
    /// Takes a queued task that is due and whose every dependency is merged.
    /// Of those it takes the one with the highest priority, then the oldest.
    /// Returns null when there is none.
    /// Start is Fresh when the task has no pull request, and otherwise what AttemptStart.For makes of the stored one.
    /// Source is ExternalReview when the task continues for an external review whose round on the current pull request started.
    /// It is Owner otherwise.
    /// For ExternalReview the request is the one of that round, and for Owner it is the text of the latest /fix or /retry.
    /// Throws StoredDataException when the stored pull request of the task is incomplete.
    /// SplitRejections counts the rejected splits of the task since its last /retry, or all of them when it was never retried.
    /// </summary>
    Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct);

    /// <summary>Throws LeaseLostException when the lease is no longer held, whatever leased state the task is in.</summary>
    Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct);

    /// <summary>
    /// Moves the task and writes the actions in one transaction, so both happen or neither does.
    /// Leaving the leased states clears the lease.
    /// Throws LeaseLostException and writes no action when the lease is no longer held.
    /// </summary>
    Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    /// <summary>
    /// Below its attempt limit the task is queued again after the delay, and at the limit it goes to NeedsHuman.
    /// With spendsAttempt false the limit rises by one first, so the attempt is not spent and the task is queued again.
    /// Throws LeaseLostException when the lease is no longer held.
    /// </summary>
    Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct);

    /// <summary>Takes every task whose lease has expired and clears its lease. The attempt is unchanged.</summary>
    Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct);

    /// <summary>
    /// Moves a NeedsHuman task back to Queued with three more attempts and returns Applied.
    /// The continuation source stays, so a retried continuation repeats the request it had.
    /// Any other state is left alone and returns NotApplicable with that state.
    /// </summary>
    Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct);

    /// <summary>
    /// Moves the task from Gated to Delivering and writes the actions in one transaction, as <see cref="TransitionAsync"/> does.
    /// When the proposal is set, the same transaction writes the merge decision on the commit that the review run recorded.
    /// An open merge decision of the task is replaced, also while the pull request is open.
    /// The owner then decides on the commit that this attempt delivers.
    /// Throws InvalidOperationException and writes nothing when the review run has no recorded verdict.
    /// Throws LeaseLostException when the lease is no longer held, and then neither the decision nor an action is written.
    /// </summary>
    Task DeliverAsync(Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    /// <summary>
    /// Moves the task from Running to AwaitingDecision with the reason.
    /// The actions are written in the same transaction, as <see cref="TransitionAsync"/> does.
    /// The same transaction writes the split decision with the split, and replaces an open one of the task.
    /// Throws InvalidOperationException and writes nothing when the plan run has no recorded split.
    /// Throws LeaseLostException when the lease is no longer held, and then neither the decision nor an action is written.
    /// </summary>
    Task ProposeSplitAsync(
        Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);
}
