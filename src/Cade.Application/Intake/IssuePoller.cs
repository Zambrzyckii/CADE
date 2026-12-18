using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Intake;

public sealed class IssuePoller(
    IOptions<IntakeOptions> options,
    IRepositoryHost host,
    IHarness harness,
    ITaskQueue queue,
    IIssueLedger issueLedger,
    IOutboxStore outbox,
    IRunEvidenceStore results,
    ISecretStore secrets,
    ILogger<IssuePoller> logger)
{
    private const string QuestionNotRecorded = "The question was not recorded.";
    private const string RetryWrongPlace = "/retry works on the issue of a task that needs you";
    private const string FixWrongPlace = "/fix works on CADE's pull request while it is open";

    internal static readonly OutboxPurpose NoProjectPurpose = OutboxPurpose.For("no-project");
    internal static readonly OutboxPurpose ReadyPurpose = OutboxPurpose.For("ready");
    internal static readonly OutboxPurpose ClearNeedsSpecPurpose = OutboxPurpose.For("clear-needs-spec");

    private HostUser? _loggedOwner;

    // One pass over every configured repository, in configuration order. A repository that fails is logged with its
    // redacted message and the pass goes on, so the report sums the repositories that finished.
    public async Task<IntakeReport> PollOnceAsync(CancellationToken ct)
    {
        var repositories = options.Value.Repositories;
        var total = new IntakeReport(0, 0, 0, 0);
        if (repositories.Count == 0)
        {
            return total;
        }

        var loaded = secrets.Read();
        var owner = await OwnerAsync(loaded, ct);
        foreach (var configured in repositories)
        {
            try
            {
                total = total.Plus(await PollRepositoryAsync(configured, owner, loaded, ct));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.IntakeRepositoryFailed(logger, configured.Repository, loaded.Redact(exception.Message));
            }
        }

        return total;
    }

    // The host caches the identity per token. The log names it on the first pass and again only when it changes.
    private async Task<HostUser> OwnerAsync(SecretSet loaded, CancellationToken ct)
    {
        var user = await host.IdentityAsync(loaded, ct);
        if (user != _loggedOwner)
        {
            Log.IntakeActsFor(logger, user.Login, user.Id);
            _loggedOwner = user;
        }

        return user;
    }

    private async Task<IntakeReport> PollRepositoryAsync(
        IntakeRepository configured, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        var repository = RepositoryId.Parse(configured.Repository);
        var baseBranch = BranchName.Parse(configured.BaseBranch);
        var listed = await host.ListOpenIssuesAsync(repository, AgentLabels.Start, owner, loaded, ct);
        var tasks = await issueLedger.IssueTasksAsync(repository, ct);
        var numbersWithTask = tasks.Select(task => task.Issue).ToHashSet();

        int issues = 0, enqueued = 0, notReady = 0;
        foreach (var issue in listed.Where(issue => !issue.IsPullRequest && issue.Author.Id == owner.Id).OrderBy(issue => issue.Number))
        {
            issues++;
            if (numbersWithTask.Contains(new IssueNumber(issue.Number)))
            {
                continue;
            }

            try
            {
                if (await EnqueueIssueAsync(repository, baseBranch, issue, ct))
                {
                    enqueued++;
                }
                else
                {
                    notReady++;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.IntakeIssueFailed(logger, issue.Number, repository, loaded.Redact(exception.Message));
            }
        }

        var closedTasks = await CloseTasksOfClosedIssuesAsync(repository, tasks, listed, loaded, ct);
        await ReportFailuresAsync(repository, tasks, loaded, ct);
        await RepairLabelsAsync(repository, tasks, listed, loaded, ct);
        await ApplyCommentsAsync(repository, tasks.Where(task => !closedTasks.Contains(task.Key)).ToList(), owner, loaded, ct);
        return new IntakeReport(issues, enqueued, notReady, closedTasks.Count);
    }

    // One report for each waiting period of a task in needs_human. The key holds the attempt and the state_since, so a
    // task that fails again is reported again and a repeated pass writes nothing.
    private async Task ReportFailuresAsync(
        RepositoryId repository, IReadOnlyList<IssueTask> tasks, SecretSet loaded, CancellationToken ct)
    {
        foreach (var task in tasks.Where(task => task.State == TaskState.NeedsHuman && !task.FailureReported))
        {
            await GuardedAsync(
                repository,
                task,
                loaded,
                async () =>
                {
                    var evidence = await ReadEvidenceAsync(repository, task, loaded, ct);
                    var purpose = FailureComment.PurposeFor(task.StateSince);
                    var target = IssueTarget.Issue(task.Issue.Value);
                    await WriteTaskActionsAsync(
                        task,
                        TaskState.NeedsHuman,
                        [
                            new PurposedOutboxAction(
                                OutboxActionType.PostComment,
                                new PostCommentPayload(repository, target, FailureComment.For(task.StateReason, evidence)),
                                purpose),
                            new PurposedOutboxAction(
                                OutboxActionType.AddLabels,
                                new AddLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                                purpose),
                        ],
                        ct);
                },
                ct);
        }
    }

    // A stored document that no longer passes the domain checks must not keep the owner without a report, so the report
    // falls back to the state reason alone. Any other failure, such as a lost connection, fails the step and is retried.
    private async Task<AttemptEvidence> ReadEvidenceAsync(RepositoryId repository, IssueTask task, SecretSet loaded, CancellationToken ct)
    {
        try
        {
            return await results.ReadAttemptAsync(task.Key, task.Attempt, ct);
        }
        catch (StoredDataException exception)
        {
            Log.IntakeIssueFailed(logger, task.Issue.Value, repository, loaded.Redact(exception.Message));
            return new AttemptEvidence([], null, null, null);
        }
    }

    private async Task WriteTaskActionsAsync(
        IssueTask task, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        var written = await outbox.EnqueueForTaskAsync(task.Key, task.Attempt, expected, actions, ct);
        if (written is OutboxWriteResult.TaskMovedOn moved)
        {
            Log.OutboxWriteSkipped(logger, task.Id.Value, moved.Current);
        }
    }

    // Compares the labels of this pass's list with the state each task had when the pass read the tasks. The labels were
    // read before the tasks, so a repair can only follow the newer state, and EnqueueForTaskAsync checks the state again.
    private async Task RepairLabelsAsync(
        RepositoryId repository, IReadOnlyList<IssueTask> tasks, IReadOnlyList<IssueSnapshot> listed, SecretSet loaded, CancellationToken ct)
    {
        var labelsOf = listed.ToDictionary(issue => issue.Number, issue => issue.Labels);
        foreach (var task in tasks.Where(task => task.State != TaskState.Closed && LabelRepair.Applies(task.State)))
        {
            if (!labelsOf.TryGetValue(task.Issue.Value, out var labels))
            {
                continue;
            }

            var actions = RepairsFor(repository, task, labels);
            if (actions.Count > 0)
            {
                await GuardedAsync(
                    repository, task, loaded, () => WriteTaskActionsAsync(task, task.State, actions, ct), ct);
            }
        }
    }

    private static List<PurposedOutboxAction> RepairsFor(RepositoryId repository, IssueTask task, IReadOnlyList<string> labels)
    {
        var actions = new List<PurposedOutboxAction>();
        var target = IssueTarget.Issue(task.Issue.Value);
        var carriesAwaiting = labels.Contains(AgentLabels.AwaitingOwner);
        var waits = task.State is TaskState.AwaitingAnswer or TaskState.AwaitingDecision
            || (task.State == TaskState.NeedsHuman && task.FailureReported);
        if (waits && !carriesAwaiting)
        {
            actions.Add(new PurposedOutboxAction(
                OutboxActionType.AddLabels,
                new AddLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                LabelRepair.Purpose("restore", task.StateSince)));
        }
        else if (!waits && task.State != TaskState.NeedsHuman && carriesAwaiting)
        {
            actions.Add(new PurposedOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                LabelRepair.Purpose("clear", task.StateSince)));
        }

        if (labels.Contains(AgentLabels.NeedsSpec))
        {
            actions.Add(new PurposedOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(repository, target, [WritableLabel.NeedsSpec]),
                ClearNeedsSpecPurpose));
        }

        return actions;
    }

    // The owner's comments on the tasks that listen, see ListeningNumber. A comment counts when the owner wrote it, it holds
    // no CADE marker and it was created after the task entered its state. The list is read from a minute earlier, because
    // the host filters on update time and the poller's clock may differ from the host's. The creation time decides.
    private async Task ApplyCommentsAsync(
        RepositoryId repository, IReadOnlyList<IssueTask> tasks, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        foreach (var task in tasks)
        {
            if (ListeningNumber(task) is not { } number)
            {
                continue;
            }

            await GuardedAsync(
                repository,
                task,
                loaded,
                async () =>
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
                },
                ct);
        }
    }

    private static IssueNumber? ListeningNumber(IssueTask task) => task.State switch
    {
        TaskState.AwaitingAnswer or TaskState.NeedsHuman => task.Issue,
        TaskState.Delivered when task.PullRequest is { State: PullRequestState.Open } link => IssueNumber.Of(link.Number),
        _ => null,
    };

    // Returns true when the comment was applied, which ends the comments of the task for this pass.
    private async Task<bool> HandleCommentAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, SecretSet loaded,
        CancellationToken ct)
    {
        switch (OwnerComment.Parse(comment.Body))
        {
            case PlainComment { Text.Length: > 0 } plain when task.State == TaskState.AwaitingAnswer:
                var evidence = await ReadEvidenceAsync(repository, task, loaded, ct);
                return await ApplyAsync(
                    repository, task, number, comment, OwnerCommandKind.Answer, plain.Text,
                    SpecAppendix.ForAnswer(evidence.Question ?? QuestionNotRecorded, plain.Text, comment.Id),
                    CommandReplies.AnswerTaken, ct);
            case PlainComment:
                return false;
            case RetryComment retry when task.State == TaskState.NeedsHuman:
                return await ApplyAsync(
                    repository, task, number, comment, OwnerCommandKind.Retry, retry.Hint,
                    SpecAppendix.ForRetry(retry.Hint, comment.Id), CommandReplies.RetryTaken, ct);
            case RetryComment:
                await IgnoreAsync(repository, task, number, comment, RetryWrongPlace, ct);
                return false;
            case FixComment fix when task.State == TaskState.Delivered:
                return await ApplyAsync(
                    repository, task, number, comment, OwnerCommandKind.Fix, fix.Request,
                    SpecAppendix.ForFix(fix.Request, comment.Id), CommandReplies.FixTaken, ct);
            case FixComment:
                await IgnoreAsync(repository, task, number, comment, FixWrongPlace, ct);
                return false;
            case UnknownComment unknown:
                await IgnoreAsync(
                    repository, task, number, comment, $"{CommentText.InlineCode(unknown.Word)} is not a command CADE knows, it knows /retry and /fix", ct);
                return false;
            case InvalidComment invalid when AnswersOrCommands(task, comment):
                await IgnoreAsync(repository, task, number, comment, invalid.Reason, ct);
                return false;
            default:
                return false;
        }
    }

    // An invalid body is answered only when it started like a command or when the task waits for an answer. A long log
    // pasted as plain talk on a failed task or a pull request gets nothing, like any plain comment.
    private static bool AnswersOrCommands(IssueTask task, IssueCommentSnapshot comment) =>
        task.State == TaskState.AwaitingAnswer || comment.Body.TrimStart().StartsWith('/');

    private async Task<bool> ApplyAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, OwnerCommandKind kind,
        string text, string appendix, string acknowledgement, CancellationToken ct)
    {
        var purpose = CommandPurpose("command", comment.Id);
        var target = IssueTarget.Issue(number.Value);
        var outcome = await issueLedger.ApplyCommandAsync(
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
                new PurposedOutboxAction(
                    OutboxActionType.PostComment, new PostCommentPayload(repository, target, acknowledgement), purpose),
            ],
            ct);

        switch (outcome)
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
                throw new InvalidOperationException($"Unknown transition result {outcome.GetType().Name}.");
        }
    }

    private async Task IgnoreAsync(
        RepositoryId repository, IssueTask task, IssueNumber number, IssueCommentSnapshot comment, string reason,
        CancellationToken ct)
    {
        await outbox.EnqueueForIssueAsync(
            task.IssueKey,
            [Comment(repository, number.Value, CommandReplies.Ignored(reason), CommandPurpose("ignored", comment.Id))],
            ct);
    }

    internal static OutboxPurpose CommandPurpose(string prefix, long commentId) => OutboxPurpose.For(prefix, commentId);

    private async Task GuardedAsync(RepositoryId repository, IssueTask task, SecretSet loaded, Func<Task> step, CancellationToken ct)
    {
        try
        {
            await step();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            Log.IntakeIssueFailed(logger, task.Issue.Value, repository, loaded.Redact(exception.Message));
        }
    }

    private async Task<bool> EnqueueIssueAsync(RepositoryId repository, BranchName baseBranch, IssueSnapshot issue, CancellationToken ct)
    {
        var issueKey = await issueLedger.RecordIssueAsync(repository, new IssueNumber(issue.Number), ct);
        var project = harness.ProjectOf(repository);
        if (project is null)
        {
            await outbox.EnqueueForIssueAsync(
                issueKey, [Comment(repository, issue.Number, ReadinessComment.NoProject, NoProjectPurpose)], ct);
            Log.IssueNotReady(logger, issue.Number, repository, 1);
            return false;
        }

        var id = IssueTaskIds.For(project.Value, issue.Number);
        var markdown = $"# {issue.Title}\n\n{issue.Body}";
        var problems = TaskSpec.Problems(id, markdown);
        if (problems.Count == 0)
        {
            try
            {
                var spec = TaskSpec.Parse(id, markdown, id.Value);
                var task = NewTask.ForIssue(repository, issue.Number, spec, baseBranch, issue.Labels);
                var result = await queue.EnqueueAsync(task, ct);
                if (result.Created)
                {
                    Log.IssueTaskCreated(logger, id.Value, issue.Number, repository);
                    await ClearNeedsSpecAsync(issueKey, repository, issue, ct);
                }

                return true;
            }
            catch (InvalidInputException exception)
            {
                problems = [exception.Message];
            }
        }

        var purpose = ReadinessComment.PurposeFor(problems);
        await outbox.EnqueueForIssueAsync(
            issueKey,
            [
                Comment(repository, issue.Number, ReadinessComment.For(problems), purpose),
                new PurposedOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(repository, IssueTarget.Issue(issue.Number), [WritableLabel.NeedsSpec]),
                    purpose),
            ],
            ct);
        Log.IssueNotReady(logger, issue.Number, repository, problems.Count);
        return false;
    }

    private Task ClearNeedsSpecAsync(IssueKey issueKey, RepositoryId repository, IssueSnapshot issue, CancellationToken ct) =>
        issue.Labels.Contains(AgentLabels.NeedsSpec)
            ? outbox.EnqueueForIssueAsync(
                issueKey,
                [
                    new PurposedOutboxAction(
                        OutboxActionType.RemoveLabels,
                        new RemoveLabelsPayload(repository, IssueTarget.Issue(issue.Number), [WritableLabel.NeedsSpec]),
                        ReadyPurpose),
                ],
                ct)
            : Task.CompletedTask;

    private async Task<HashSet<TaskKey>> CloseTasksOfClosedIssuesAsync(
        RepositoryId repository, IReadOnlyList<IssueTask> tasks, IReadOnlyList<IssueSnapshot> listed, SecretSet loaded, CancellationToken ct)
    {
        var listedNumbers = listed.Select(issue => issue.Number).ToHashSet();
        var closed = new HashSet<TaskKey>();
        foreach (var task in tasks.Where(task => task.State != TaskState.Closed && !listedNumbers.Contains(task.Issue.Value)))
        {
            try
            {
                var issue = await host.FindIssueAsync(repository, task.Issue, loaded, ct);
                if ((issue is null || issue.State == IssueState.Closed)
                    && await issueLedger.CloseAsync(task.Key, ct) is TransitionResult.Applied)
                {
                    closed.Add(task.Key);
                    Log.IssueTaskClosed(logger, task.Id.Value, task.Issue.Value, repository);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.IntakeIssueFailed(logger, task.Issue.Value, repository, loaded.Redact(exception.Message));
            }
        }

        return closed;
    }

    private static PurposedOutboxAction Comment(RepositoryId repository, int number, string body, OutboxPurpose purpose) =>
        new(OutboxActionType.PostComment, new PostCommentPayload(repository, IssueTarget.Issue(number), body), purpose);
}
