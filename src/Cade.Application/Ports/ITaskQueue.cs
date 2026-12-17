using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface ITaskQueue
{
    // Inserts the task, its parent and its dependencies in one transaction. A task that already exists for the same
    // source and external id comes back with Created false and nothing is written. Throws InvalidInputException when a
    // dependency or the parent is unknown or a feature depends on no spec task, and then nothing is inserted.
    // A GitHubIssue task needs IssueNumber and an id that IssueTaskIds.TryRead accepts, else ArgumentException. The
    // external id and the issues row use the lowercase repository. The same transaction creates the issues row of the
    // repository and the number when it is missing and sets its task_id. The labels are stored. The external id must be the
    // lowercase repository, '#' and IssueNumber, else ArgumentException. An issues row that belongs to another task throws
    // InvalidInputException and nothing is inserted.
    // A file task with an id that IssueTaskIds.TryRead accepts throws InvalidInputException (IssueTaskIds.ReservedMessage).
    // A slug that another task already holds throws InvalidInputException "Task <id> already exists for another issue or file.".
    Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct);

    // Takes the queued task with the highest priority, then the oldest, whose available_at has passed and whose every
    // dependency is merged. Returns null when there is none. QueuedTask carries the issue number and the labels of an
    // issue task. It carries PullRequest whenever the task has a pull request number, pushed_sha and merge_state, with the merge
    // state and the command of the latest owner command, null when there is none.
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

    Task<TaskState?> StateOfAsync(TaskId task, CancellationToken ct);

    // The tasks whose pull request is open, so whose merge_state is open.
    Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct);

    // Moves the task from gated to delivering and writes the actions in one transaction, as TransitionAsync does. When the
    // proposal is set, the same transaction writes the merge decision (task_id, action merge, category, proposal,
    // proposal_run_id), with proposed_at taken from result->>'recordedAt' and reviewed_sha from result->>'commit' of the
    // review run, read in SQL. A task with no
    // merge decision without a verdict gets a new one. An open decision is replaced in place when the pull request is no
    // longer open (merge_state is not open), because the proposal is stale then, and it is left as it is while merge_state is
    // open. A review run without recordedAt throws InvalidOperationException "Review run <id> has no
    // recorded verdict." and nothing is written. Throws LeaseLostException when the lease is no longer held, and then neither
    // the decision nor an action is written.
    Task DeliverAsync(Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Writes one finished state of a pull request in one transaction. Open changes nothing, and so does a task whose
    // merge_state is no longer open, so a state is recorded once. Merged or Closed sets merge_state, merged_sha (the head
    // when merged) and merge_changed_at. Every merge decision of the task whose decision is null gets merged_as_is when the
    // head equals its reviewed_sha, the commit the review of the proposal saw, merged_after_changes when it differs or
    // reviewed_sha is null, closed when the pull request closed, and decided_at.
    // Closed moves no task that depends on this one. ParkBlockedTasksAsync moves the queued dependents to needs_human.
    // For Merged and Closed the actions are written in the same transaction with the task's current attempt. For Open, and
    // for a state that was already recorded, none is written.
    Task RecordPullRequestStateAsync(
        long taskId, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Moves every queued task that has a dependency whose pull request was closed to needs_human, with the reason naming
    // that dependency. It is the one path that parks dependents, and the merge observer calls it once per observation pass.
    // It takes the dependents that were queued at the close and catches a task that was retried or enqueued after the close
    // was recorded. Returns the moved tasks.
    Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct);

    // Every issue task of the repository, closed ones included, ordered by issue number.
    Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct);

    // The id of the issues row of the repository and the number, inserted when missing.
    Task<long> RecordIssueAsync(RepositoryId repository, int number, CancellationToken ct);

    // Moves the task to closed with the reason "issue closed" from queued, awaiting_answer, awaiting_decision, delivered
    // or needs_human, and returns Applied with the state it closed from. Returns AlreadyThere for a closed task and
    // NotApplicable with the state in any other state, and changes nothing. Returns Missing when no task has the id.
    Task<TransitionResult> CloseAsync(long taskId, CancellationToken ct);

    // Applies an owner command in one transaction. The comment id is recorded once, so the same comment is
    // AlreadyThere the second time. The command applies when its attempt is the attempt of the task and the state fits,
    // which is awaiting_answer for an answer, needs_human for a retry and delivered with an open pull request for a fix.
    // Otherwise nothing is written and the result is NotApplicable. Applying appends the appendix to the spec, queues the
    // task with three more attempts and writes the actions, all together, and the result is Applied from the state it read
    // to queued. AlreadyThere and NotApplicable carry the current state. Every action needs a purpose, else
    // ArgumentException, so its key cannot collide with an action of the pipeline.
    Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // The merge state of the task, or null when it has no pull request.
    Task<PullRequestState?> MergeStateOfAsync(long taskId, CancellationToken ct);
}
