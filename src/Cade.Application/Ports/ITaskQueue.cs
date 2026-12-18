using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface ITaskQueue
{
    // Inserts the task, its parent and its dependencies in one transaction. A task that already exists for the same
    // source and external id comes back with Created false and nothing is written. Throws InvalidInputException when a
    // dependency or the parent is unknown or a feature depends on no spec task, and then nothing is inserted.
    // NewTask checks the id and the external id of a GitHubIssue task at construction. The
    // external id and the issues row use the lowercase repository. The same transaction creates the issues row of the
    // repository and the number when it is missing and sets its task_id. The labels are stored. An issues row that belongs to
    // another task throws InvalidInputException and nothing is inserted.
    // A file task with an id that IssueTaskIds.TryRead accepts throws InvalidInputException (IssueTaskIds.ReservedMessage).
    // A slug that another task already holds throws InvalidInputException "Task <id> already exists for another issue or file.".
    Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct);

    // Takes the queued task with the highest priority, then the oldest, whose available_at has passed and whose every
    // dependency is merged. Returns null when there is none. QueuedTask carries the issue number and the labels of an
    // issue task. Its Start is Fresh when the task has neither a pull request number nor a merge_state, and otherwise
    // AttemptStart.For of the two, pushed_sha, the argument of the latest /fix or /retry with text, and whether a retry
    // came after the pull request was merged or closed. A row with only one of the two, or with both and no pushed_sha,
    // throws StoredDataException.
    Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct);

    // Extends the lease. Throws LeaseLostException when the lease is no longer held, whatever leased state the task is in.
    Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct);

    // Moves the task and writes the outbox actions in one transaction, so both happen or neither does. Leaving the
    // leased states clears the lease. Throws LeaseLostException, and writes no action, when the lease is no longer held.
    Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Below the attempt limit the task is queued again after the delay. At the limit it goes to needs_human.
    // With spendsAttempt false the same update raises max_attempt by one and tests the raised limit, so the attempt is not
    // spent and a claimed task, whose attempt is at most max_attempt, is queued again.
    // Returns the new state. Throws LeaseLostException when the lease is no longer held.
    Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct);

    // Takes every task whose lease has expired. The attempt is unchanged and the lease is cleared.
    Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct);

    // Moves a needs_human task back to queued with three more attempts and returns Applied. Any other state is left alone
    // and returns NotApplicable with that state, and an id that no task has returns Missing.
    Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct);

    // Moves the task from gated to delivering and writes the actions in one transaction, as TransitionAsync does. When the
    // proposal is set, the same transaction writes the merge decision (task_id, action merge, category, proposal,
    // proposal_run_id), with proposed_at taken from result->>'recordedAt' and reviewed_sha from result->>'commit' of the
    // review run, read in SQL. A task with no
    // open merge decision gets a new one. An open decision is replaced in place when the pull request is no
    // longer open (merge_state is not open), because the proposal is stale then, and it is left as it is while merge_state is
    // open. A review run without recordedAt throws InvalidOperationException "Review run <id> has no
    // recorded verdict." and nothing is written. Throws LeaseLostException when the lease is no longer held, and then neither
    // the decision nor an action is written.
    Task DeliverAsync(Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);
}
