using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface IIssueLedger
{
    // Every issue task of the repository, closed ones included, ordered by issue number.
    // ProposedSplit is the highest number among the issues that CADE filed to replace the task, null without one.
    // ProposalPending is true while a create_issue action of the task is pending.
    // Both are read in one statement with the state, and the outbox records the issue in the transaction that ends the
    // action, so a filed issue is never missing from both.
    Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct);

    // The key of the issues row of the repository and the number, inserted when missing.
    Task<IssueKey> RecordIssueAsync(RepositoryId repository, IssueNumber number, CancellationToken ct);

    // Moves the task to closed with the reason "issue closed" from queued, awaiting_answer, awaiting_decision, delivered
    // or needs_human.
    // That move returns Applied with the state it closed from.
    // Returns AlreadyThere for a closed task and changes nothing.
    // Returns NotApplicable with the state in any other state and changes nothing.
    // Returns Missing when no task has the key.
    Task<TransitionResult> CloseAsync(TaskKey task, CancellationToken ct);

    // The issues of the repository that CADE filed for a finding whose file_finding decision is open, by issue number.
    // A finding whose issue was not created is left out.
    Task<IReadOnlyList<FiledIssue>> FiledIssuesAsync(RepositoryId repository, CancellationToken ct);

    // Sets the open file_finding decision of the finding to accepted, with decided_at.
    // Returns AlreadyDecided and changes nothing when the finding has no open one.
    Task<FindingDecisionResult> AcceptFindingAsync(FindingKey finding, CancellationToken ct);

    // The same with rejected.
    Task<FindingDecisionResult> RejectFindingAsync(FindingKey finding, CancellationToken ct);

    // The split of the task's open approve_split decision, or null when the task has none.
    Task<SplitProposal?> OpenSplitAsync(TaskKey task, CancellationToken ct);

    // Applies an owner command in one transaction.
    // The comment id is recorded once, so the same comment is AlreadyThere the second time.
    // The command applies when its attempt is the attempt of the task and the state fits.
    // The state fits when it is awaiting_answer for an answer, needs_human for a retry, delivered with an open pull
    // request for a fix, and awaiting_decision with an open approve_split decision for an approve or a reject.
    // A command that does not apply writes nothing and its result is NotApplicable.
    // The actions are written with the attempt of the command, which is then the attempt of the task.
    // An approve sets the decision to approved, closes the task with the reason "split approved", appends nothing and
    // writes the actions, all together. Its result is Applied from awaiting_decision to closed.
    // A reject sets the decision to rejected and then applies like every other command.
    // Every other command appends the appendix to the spec, queues the task with three more attempts and writes the actions,
    // all together.
    // A fix, a retry with text and a reject also set the continuation source to owner.
    // An answer and a retry without text keep it, so an external review round goes on as one.
    // The result of queueing is Applied from the state it read to queued.
    // AlreadyThere and NotApplicable carry the current state.
    Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);
}
