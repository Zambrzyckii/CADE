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
    /// <summary>
    /// Every issue task of the repository, closed ones included, ordered by issue number.
    /// ProposedSplit is the highest number among the issues that CADE filed to replace the task, null without one.
    /// ProposalPending is true while an action that creates an issue for the task is pending.
    /// Both are read at one moment with the state, so a filed issue is never missing from both.
    /// </summary>
    Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct);

    /// <summary>Returns the key of the issue, which is recorded when it is missing.</summary>
    Task<IssueKey> RecordIssueAsync(RepositoryId repository, IssueNumber number, CancellationToken ct);

    /// <summary>
    /// Closes the task with the reason "issue closed" from Queued, AwaitingAnswer, AwaitingDecision, Delivered or NeedsHuman.
    /// A closed task returns AlreadyThere and any other state NotApplicable, and nothing changes.
    /// </summary>
    Task<TransitionResult> CloseAsync(TaskKey task, CancellationToken ct);

    /// <summary>
    /// The issues of the repository that CADE filed for a finding whose decision is open, ordered by issue number.
    /// A finding whose issue was not created is left out.
    /// </summary>
    Task<IReadOnlyList<FiledIssue>> FiledIssuesAsync(RepositoryId repository, CancellationToken ct);

    /// <summary>Returns AlreadyDecided and changes nothing when the finding has no open decision.</summary>
    Task<FindingDecisionResult> AcceptFindingAsync(FindingKey finding, CancellationToken ct);

    /// <summary>Returns AlreadyDecided and changes nothing when the finding has no open decision.</summary>
    Task<FindingDecisionResult> RejectFindingAsync(FindingKey finding, CancellationToken ct);

    /// <summary>Null when the task has no open split decision.</summary>
    Task<SplitProposal?> OpenSplitAsync(TaskKey task, CancellationToken ct);

    /// <summary>
    /// Applies an owner command in one transaction.
    /// The comment id is recorded once, so the same comment is AlreadyThere the second time.
    /// The command applies when its attempt is the attempt of the task and the state fits.
    /// The state fits an answer in AwaitingAnswer, a retry in NeedsHuman and a fix in Delivered with an open pull request.
    /// It fits an approve or a reject in AwaitingDecision with an open split decision.
    /// A command that does not apply writes nothing and its result is NotApplicable.
    /// The actions are written with the attempt of the command, which is then the attempt of the task.
    /// An approve sets the decision to approved, appends nothing and closes the task with the reason "split approved".
    /// A reject sets the decision to rejected and then applies like every other command.
    /// Every other command appends the appendix to the spec and queues the task with three more attempts.
    /// A fix, a retry with text and a reject also set the continuation source to the owner.
    /// An answer and a retry without text keep it, so an external review round goes on as one.
    /// </summary>
    Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);
}
