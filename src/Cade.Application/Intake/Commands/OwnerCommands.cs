using Cade.Application.Intake.Failures;
using Cade.Application.Intake.OwnerComments;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Domain.Issues;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake.Commands;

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
            if (OwnerCommandKinds.ListeningNumber(task.State, task.Issue, task.PullRequest) is not { } number)
            {
                continue;
            }

            var handle = () => HandleCommentsAsync(repository, task, number, owner, loaded, ct);
            await IssueGuard.RunAsync(logger, repository, task.Issue.Value, loaded, handle, ct);
        }
    }

    internal static OutboxPurpose CommandPurpose(string prefix, long commentId) => OutboxPurpose.For(prefix, commentId);

    // Null for a comment that is no new one of the owner. A command of the panel comes back without the line of its marker.
    private static IssueCommentSnapshot? OwnerCommentOf(IssueCommentSnapshot comment, HostUser owner, IssueTask task)
    {
        if (comment.Author.Id != owner.Id)
        {
            return null;
        }

        if (comment.CreatedAt < ListeningStart.Of(task.StateSince))
        {
            return null;
        }

        return CommandMarker.OwnerText(comment.Body, task.Key, task.Attempt) is { } text ? comment with { Body = text } : null;
    }

    /// <summary>
    /// The list starts one minute before the state, because the host filters on update time and its clock may differ.
    /// The creation time of a comment decides whether it counts.
    /// </summary>
    private async Task HandleCommentsAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        var listed = await host.ListCommentsAsync(repository, number, task.StateSince.AddMinutes(-1), loaded, ct);
        var comments = listed
            .Select(comment => OwnerCommentOf(comment, owner, task))
            .OfType<IssueCommentSnapshot>()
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

    // True when the comment was applied, which ends the comments of the task for this pass.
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

    // An applied comment is listed again when the task waits anew in the second of that comment.
    private async Task IgnoreAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, string reason,
        CancellationToken ct)
    {
        if (await issueLedger.IsAppliedAsync(new CommentId(comment.Id), ct))
        {
            return;
        }

        var reply = CommandReplies.Ignored(reason);
        await outbox.EnqueueForIssueAsync(
            task.IssueKey, [IssueIngest.Comment(repository, number.Value, reply, CommandPurpose("ignored", comment.Id))], ct);
    }

    // A long log pasted as plain talk on a failed task or pull request gets no reply, like any plain comment.
    private static bool AnswersOrCommands(IssueTask task, IssueCommentSnapshot comment) =>
        task.State == TaskState.AwaitingAnswer || comment.Body.TrimStart().StartsWith('/');
}
