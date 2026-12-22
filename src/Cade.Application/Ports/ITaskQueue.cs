using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface ITaskQueue
{
    // Inserts the task, its parent and its dependencies in one transaction.
    // A task that already exists for the same source and external id comes back with Created false and nothing is written.
    // Throws InvalidInputException when a dependency or the parent is unknown, and then nothing is inserted.
    // Throws InvalidInputException when a feature depends on no spec task, and then nothing is inserted.
    // NewTask checks the id and the external id of a GitHubIssue task at construction.
    // The external id and the issues row use the lowercase repository.
    // The same transaction creates the issues row of the repository and the number when it is missing.
    // The same transaction sets the task_id of that issues row.
    // The labels are stored.
    // An issues row that belongs to another task throws InvalidInputException and nothing is inserted.
    // A file task with an id that IssueTaskIds.TryRead accepts throws InvalidInputException (IssueTaskIds.ReservedMessage).
    // A slug that another task already holds throws InvalidInputException "Task <id> already exists for another issue or file.".
    Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct);

    // Takes a queued task whose available_at has passed and whose every dependency is merged.
    // Of those it takes the one with the highest priority, then the oldest.
    // Returns null when there is none.
    // QueuedTask carries the issue number and the labels of an issue task.
    // Its Start is Fresh when the task has neither a pull request number nor a merge_state.
    // Otherwise its Start is AttemptStart.For of the two, pushed_sha, the request, the source, and whether a retry came after
    // the pull request was merged or closed.
    // QueuedTask.Source is ExternalReview when continuation_source is external_review and a review round of the current pull
    // request started, and Owner otherwise.
    // For ExternalReview the request is the one of that round.
    // For Owner it is the argument of the latest /fix or /retry with text.
    // A row with only one of the two throws StoredDataException.
    // A row with both and no pushed_sha throws StoredDataException.
    // QueuedTask.SplitRejections counts the rejected approve_split decisions of the task decided after its last /retry, or
    // all of them when it was never retried.
    Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct);

    // Extends the lease.
    // Throws LeaseLostException when the lease is no longer held, whatever leased state the task is in.
    Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct);

    // Moves the task and writes the outbox actions in one transaction, so both happen or neither does.
    // Leaving the leased states clears the lease.
    // Throws LeaseLostException, and writes no action, when the lease is no longer held.
    Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Below the attempt limit the task is queued again after the delay.
    // At the limit it goes to needs_human.
    // With spendsAttempt false the same update raises max_attempt by one and tests the raised limit, so the attempt is not
    // spent and a claimed task, whose attempt is at most max_attempt, is queued again.
    // Returns the new state.
    // Throws LeaseLostException when the lease is no longer held.
    Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct);

    // Takes every task whose lease has expired.
    // The attempt is unchanged.
    // The lease is cleared.
    Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct);

    // Moves a needs_human task back to queued with three more attempts and returns Applied.
    // continuation_source stays, so a retried continuation repeats the request it had.
    // Any other state is left alone and returns NotApplicable with that state.
    // An id that no task has returns Missing.
    Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct);

    // Moves the task from gated to delivering and writes the actions in one transaction, as TransitionAsync does.
    // When the proposal is set, the same transaction writes the merge decision (task_id, action merge, category, proposal,
    // proposal_run_id).
    // It takes proposed_at from result->>'recordedAt' and reviewed_sha from result->>'commit' of the review run, read in SQL.
    // A task with no open merge decision gets a new one.
    // An open decision is replaced in place, also while the pull request is open, because the owner decides on the commit
    // that this attempt delivers.
    // A review run without recordedAt throws InvalidOperationException "Review run <id> has no recorded verdict." and
    // nothing is written.
    // Throws LeaseLostException when the lease is no longer held, and then neither the decision nor an action is written.
    Task DeliverAsync(Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Moves the task from running to awaiting_decision with the reason and writes the actions in one transaction, as
    // TransitionAsync does.
    // The same transaction writes the approve_split decision (task_id, action approve_split, category, proposal split, the
    // plan run as proposal_run_id, the split as payload).
    // It takes proposed_at from result->>'recordedAt' of the plan run, read in SQL.
    // An open approve_split decision of the task is replaced in place.
    // A plan run without a recorded split throws InvalidOperationException "Plan run <id> has no recorded split." and
    // nothing is written.
    // Throws LeaseLostException when the lease is no longer held, and then neither the decision nor an action is written.
    Task ProposeSplitAsync(
        Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);
}
