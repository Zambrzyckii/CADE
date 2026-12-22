using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Issues;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

public sealed class OwnerCommands(
    IRepositoryHost host, IIssueLedger issueLedger, IOutboxStore outbox, FailureReports failureReports,
    ILogger<IssuePoller> logger)
{
    private const string QuestionNotRecorded = "The question was not recorded.";
    private const string RetryWrongPlace = "/retry works on the issue of a task that needs you";
    private const string FixWrongPlace = "/fix works on CADE's pull request while it is open";
    private const string SplitWrongPlace = "/approve and /reject work on an epic whose split waits for you";

    public async Task ApplyAsync(
        RepositoryId repository, IReadOnlyList<IssueTask> tasks, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        foreach (var task in tasks)
        {
            if (ListeningNumber(task) is not { } number)
            {
                continue;
            }

            await IssueGuard.RunAsync(
                logger,
                repository,
                task.Issue.Value,
                loaded,
                () => HandleCommentsAsync(repository, task, number, owner, loaded, ct),
                ct);
        }
    }

    internal static OutboxPurpose CommandPurpose(string prefix, long commentId) => OutboxPurpose.For(prefix, commentId);

    private static IssueNumber? ListeningNumber(IssueTask task) => task.State switch
    {
        TaskState.AwaitingAnswer or TaskState.NeedsHuman or TaskState.AwaitingDecision => task.Issue,
        TaskState.Delivered when task.PullRequest is { State: PullRequestState.Open } link => IssueNumber.Of(link.Number),
        _ => null,
    };

    // The owner's comments on a task that listens. A comment counts when the owner wrote it, it holds no CADE marker and it
    // was created after the task entered its state. The list is read from a minute earlier, because the host filters on
    // update time and the poller's clock may differ from the host's. The creation time decides.
    private async Task HandleCommentsAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        var listed = await host.ListCommentsAsync(repository, number, task.StateSince.AddMinutes(-1), loaded, ct);
        var comments = listed
            .Where(comment => comment.Author.Id == owner.Id
                && !comment.Body.Contains(OutboxMarker.Prefix, StringComparison.Ordinal)
                && comment.CreatedAt > task.StateSince)
            .OrderBy(comment => comment.CreatedAt)
            .ThenBy(comment => comment.Id);
        foreach (var comment in comments)
        {
            if (await HandleCommentAsync(repository, task, number, comment, loaded, ct))
            {
                break;
            }
        }
    }

    // Returns true when the comment was applied, which ends the comments of the task for this pass.
    private async Task<bool> HandleCommentAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, SecretSet loaded,
        CancellationToken ct)
    {
        switch (OwnerComment.Parse(comment.Body))
        {
            case PlainComment { Text.Length: > 0 } plain when task.State == TaskState.AwaitingAnswer:
                var evidence = await failureReports.ReadEvidenceAsync(repository, task, loaded, ct);
                return await ApplyCommandAsync(
                    repository: repository,
                    task: task,
                    number: number,
                    comment: comment,
                    kind: OwnerCommandKind.Answer,
                    text: plain.Text,
                    appendix: SpecAppendix.ForAnswer(
                        question: evidence.Question ?? QuestionNotRecorded, answer: plain.Text, commentId: comment.Id),
                    acknowledgement: CommandReplies.AnswerTaken,
                    children: [],
                    ct: ct);
            case PlainComment:
                return false;
            case RetryComment retry when task.State == TaskState.NeedsHuman:
                return await ApplyCommandAsync(
                    repository: repository,
                    task: task,
                    number: number,
                    comment: comment,
                    kind: OwnerCommandKind.Retry,
                    text: retry.Hint,
                    appendix: SpecAppendix.ForRetry(retry.Hint, comment.Id),
                    acknowledgement: CommandReplies.RetryTaken,
                    children: [],
                    ct: ct);
            case RetryComment:
                await IgnoreAsync(repository, task, number, comment, RetryWrongPlace, ct);
                return false;
            case FixComment fix when task.State == TaskState.Delivered:
                return await ApplyCommandAsync(
                    repository: repository,
                    task: task,
                    number: number,
                    comment: comment,
                    kind: OwnerCommandKind.Fix,
                    text: fix.Request,
                    appendix: SpecAppendix.ForFix(fix.Request, comment.Id),
                    acknowledgement: CommandReplies.FixTaken,
                    children: [],
                    ct: ct);
            case FixComment:
                await IgnoreAsync(repository, task, number, comment, FixWrongPlace, ct);
                return false;
            case ApproveComment:
                return await ApproveAsync(repository, task, number, comment, ct);
            case RejectComment reject:
                return await RejectAsync(repository, task, number, comment, reject.Reason, ct);
            case UnknownComment unknown:
                await IgnoreAsync(
                    repository,
                    task,
                    number,
                    comment,
                    $"{CommentText.InlineCode(unknown.Word)} is not a command CADE knows, "
                    + "it knows /retry, /fix, /approve and /reject",
                    ct);
                return false;
            case InvalidComment invalid when AnswersOrCommands(task, comment):
                await IgnoreAsync(repository, task, number, comment, invalid.Reason, ct);
                return false;
            default:
                return false;
        }
    }

    // The create_issue actions are built from the split read here and written with the attempt of the task as read for
    // this pass. The ledger applies the command only while the task is still at that attempt, so each child names its
    // dependencies by the keys the ledger writes.
    private async Task<bool> ApproveAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, CancellationToken ct)
    {
        if (await OpenSplitAsync(task, ct) is not { } split)
        {
            await IgnoreAsync(repository, task, number, comment, SplitWrongPlace, ct);
            return false;
        }

        return await ApplyCommandAsync(
            repository: repository,
            task: task,
            number: number,
            comment: comment,
            kind: OwnerCommandKind.Approve,
            text: "",
            appendix: "",
            acknowledgement: CommandReplies.ApproveTaken,
            children: SplitIssues.ActionsFor(
                repository: repository,
                epic: task.Key,
                attempt: task.Attempt,
                epicIssue: task.Issue,
                split: split,
                commentId: comment.Id),
            ct: ct);
    }

    private async Task<bool> RejectAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, string reason,
        CancellationToken ct)
    {
        if (await OpenSplitAsync(task, ct) is null)
        {
            await IgnoreAsync(repository, task, number, comment, SplitWrongPlace, ct);
            return false;
        }

        return await ApplyCommandAsync(
            repository: repository,
            task: task,
            number: number,
            comment: comment,
            kind: OwnerCommandKind.Reject,
            text: reason,
            appendix: SpecAppendix.ForReject(reason, comment.Id),
            acknowledgement: CommandReplies.RejectTaken,
            children: [],
            ct: ct);
    }

    private async Task<SplitProposal?> OpenSplitAsync(IssueTask task, CancellationToken ct) =>
        task.State == TaskState.AwaitingDecision ? await issueLedger.OpenSplitAsync(task.Key, ct) : null;

    private async Task<bool> ApplyCommandAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, OwnerCommandKind kind,
        string text, string appendix, string acknowledgement, IReadOnlyList<PurposedOutboxAction> children,
        CancellationToken ct)
    {
        var purpose = CommandPurpose("command", comment.Id);
        var target = IssueTarget.Issue(number.Value);
        var result = await issueLedger.ApplyCommandAsync(
            new OwnerCommand(
                TaskKey: task.Key,
                Attempt: task.Attempt,
                CommentId: new CommentId(comment.Id),
                Kind: kind,
                Text: text,
                CommentedAt: comment.CreatedAt),
            appendix,
            [
                new PurposedOutboxAction(
                    OutboxActionType.RemoveLabels,
                    new RemoveLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                    purpose),
                IssueIngest.Comment(repository, number.Value, acknowledgement, purpose),
                .. children,
            ],
            ct);

        switch (result)
        {
            case TransitionResult.Applied:
                Log.OwnerCommandApplied(logger, kind, task.Id.Value, comment.Id);
                return true;
            case TransitionResult.NotApplicable notApplicable:
                await IgnoreAsync(repository, task, number, comment, $"the task is now {notApplicable.Current.Name}", ct);
                return false;
            case TransitionResult.AlreadyThere:
                return false;
            default:
                throw new InvalidOperationException($"Unknown transition result {result.GetType().Name}.");
        }
    }

    private async Task IgnoreAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, string reason,
        CancellationToken ct)
    {
        var reply = CommandReplies.Ignored(reason);
        await outbox.EnqueueForIssueAsync(
            task.IssueKey, [IssueIngest.Comment(repository, number.Value, reply, CommandPurpose("ignored", comment.Id))], ct);
    }

    // An invalid body is answered only when it started like a command or when the task waits for an answer. A long log
    // pasted as plain talk on a failed task or a pull request gets nothing, like any plain comment.
    private static bool AnswersOrCommands(IssueTask task, IssueCommentSnapshot comment) =>
        task.State == TaskState.AwaitingAnswer || comment.Body.TrimStart().StartsWith('/');
}
