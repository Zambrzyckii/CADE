using System.Globalization;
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
    IOutboxStore outbox,
    IRunResultStore results,
    ISecretStore secrets,
    ILogger<IssuePoller> logger)
{
    private const string NoProjectPurpose = "no-project";
    private const string ReadyPurpose = "ready";
    private const string ClearNeedsSpecPurpose = "clear-needs-spec";

    private HostUser? _owner;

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

        var loaded = secrets.Load();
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

    private async Task<HostUser> OwnerAsync(SecretSet loaded, CancellationToken ct)
    {
        if (_owner is not null)
        {
            return _owner;
        }

        var user = await host.GetTokenUserAsync(loaded, ct);
        Log.IntakeActsFor(logger, user.Login, user.Id);
        return _owner = user;
    }

    private async Task<IntakeReport> PollRepositoryAsync(
        IntakeRepository configured, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        var repository = RepositoryId.Parse(configured.Repository);
        var baseBranch = BranchName.Parse(configured.BaseBranch);
        var listed = await host.ListOpenIssuesAsync(repository, AgentLabels.Start, owner, loaded, ct);
        var tasks = await queue.IssueTasksAsync(repository, ct);
        var numbersWithTask = tasks.Select(task => task.Issue).ToHashSet();

        int issues = 0, enqueued = 0, notReady = 0;
        foreach (var issue in listed.Where(issue => !issue.IsPullRequest && issue.Author.Id == owner.Id).OrderBy(issue => issue.Number))
        {
            issues++;
            if (numbersWithTask.Contains(issue.Number))
            {
                continue;
            }

            try
            {
                if (await IngestAsync(repository, baseBranch, issue, ct))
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

        var closed = await CloseTasksOfClosedIssuesAsync(repository, tasks, listed, loaded, ct);
        await ReportFailuresAsync(repository, tasks, loaded, ct);
        await RepairLabelsAsync(repository, tasks, listed, loaded, ct);
        return new IntakeReport(issues, enqueued, notReady, closed);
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
                    var purpose = FailureReport.PurposeFor(task.StateSince);
                    var target = IssueTarget.Issue(task.Issue);
                    await outbox.EnqueueForTaskAsync(
                        task.TaskId,
                        task.Attempt,
                        TaskState.NeedsHuman,
                        [
                            new NewOutboxAction(
                                OutboxActionType.PostComment,
                                new PostCommentPayload(repository, target, FailureReport.For(task.StatusReason, evidence)),
                                purpose),
                            new NewOutboxAction(
                                OutboxActionType.AddLabels, new AddLabelsPayload(repository, target, [AgentLabels.AwaitingOwner]), purpose),
                        ],
                        ct);
                },
                ct);
        }
    }

    // A stored document that no longer passes the domain checks must not keep the owner without a report, so the report
    // falls back to the status reason alone. Any other failure, such as a lost connection, fails the step and is retried.
    private async Task<AttemptEvidence> ReadEvidenceAsync(RepositoryId repository, IssueTask task, SecretSet loaded, CancellationToken ct)
    {
        try
        {
            return await results.ReadAttemptAsync(task.TaskId, task.Attempt, ct);
        }
        catch (InvalidInputException exception)
        {
            Log.IntakeIssueFailed(logger, task.Issue, repository, loaded.Redact(exception.Message));
            return new AttemptEvidence([], null, null, null);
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
            if (!labelsOf.TryGetValue(task.Issue, out var labels))
            {
                continue;
            }

            var actions = RepairsFor(repository, task, labels);
            if (actions.Count > 0)
            {
                await GuardedAsync(
                    repository, task, loaded, () => outbox.EnqueueForTaskAsync(task.TaskId, task.Attempt, task.State, actions, ct), ct);
            }
        }
    }

    private static List<NewOutboxAction> RepairsFor(RepositoryId repository, IssueTask task, IReadOnlyList<string> labels)
    {
        var actions = new List<NewOutboxAction>();
        var target = IssueTarget.Issue(task.Issue);
        var carriesAwaiting = labels.Contains(AgentLabels.AwaitingOwner);
        var waits = task.State is TaskState.AwaitingAnswer or TaskState.AwaitingDecision
            || (task.State == TaskState.NeedsHuman && task.FailureReported);
        if (waits && !carriesAwaiting)
        {
            actions.Add(new NewOutboxAction(
                OutboxActionType.AddLabels,
                new AddLabelsPayload(repository, target, [AgentLabels.AwaitingOwner]),
                LabelRepair.Purpose("restore", task.StateSince)));
        }
        else if (!waits && task.State != TaskState.NeedsHuman && carriesAwaiting)
        {
            actions.Add(new NewOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(repository, target, [AgentLabels.AwaitingOwner]),
                LabelRepair.Purpose("clear", task.StateSince)));
        }

        if (labels.Contains(AgentLabels.NeedsSpec))
        {
            actions.Add(new NewOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(repository, target, [AgentLabels.NeedsSpec]),
                ClearNeedsSpecPurpose));
        }

        return actions;
    }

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
            Log.IntakeIssueFailed(logger, task.Issue, repository, loaded.Redact(exception.Message));
        }
    }

    private async Task<bool> IngestAsync(RepositoryId repository, BranchName baseBranch, IssueSnapshot issue, CancellationToken ct)
    {
        var row = await queue.RecordIssueAsync(repository, issue.Number, ct);
        var project = harness.ProjectOf(repository);
        if (project is null)
        {
            await outbox.EnqueueForIssueAsync(
                row, [Comment(repository, issue.Number, ReadinessComment.NoProject, NoProjectPurpose)], ct);
            Log.IssueNotReady(logger, issue.Number, repository, 1);
            return false;
        }

        var id = IssueTaskIds.For(project, issue.Number);
        var markdown = $"# {issue.Title}\n\n{issue.Body}";
        var problems = TaskSpec.Problems(id, markdown);
        if (problems.Count == 0)
        {
            try
            {
                var spec = TaskSpec.Parse(id, markdown, id.Value);
                var task = new NewTask(
                    TaskSource.GitHubIssue, ExternalId(repository, issue.Number), spec, repository, baseBranch, 0)
                {
                    IssueNumber = issue.Number,
                    Labels = issue.Labels,
                };
                var result = await queue.EnqueueAsync(task, ct);
                if (result.Created)
                {
                    Log.IssueTaskCreated(logger, id.Value, issue.Number, repository);
                    await ClearNeedsSpecAsync(row, repository, issue, ct);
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
            row,
            [
                Comment(repository, issue.Number, ReadinessComment.For(problems), purpose),
                new NewOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(repository, IssueTarget.Issue(issue.Number), [AgentLabels.NeedsSpec]),
                    purpose),
            ],
            ct);
        Log.IssueNotReady(logger, issue.Number, repository, problems.Count);
        return false;
    }

    private Task ClearNeedsSpecAsync(long row, RepositoryId repository, IssueSnapshot issue, CancellationToken ct) =>
        issue.Labels.Contains(AgentLabels.NeedsSpec)
            ? outbox.EnqueueForIssueAsync(
                row,
                [
                    new NewOutboxAction(
                        OutboxActionType.RemoveLabels,
                        new RemoveLabelsPayload(repository, IssueTarget.Issue(issue.Number), [AgentLabels.NeedsSpec]),
                        ReadyPurpose),
                ],
                ct)
            : Task.CompletedTask;

    private async Task<int> CloseTasksOfClosedIssuesAsync(
        RepositoryId repository, IReadOnlyList<IssueTask> tasks, IReadOnlyList<IssueSnapshot> listed, SecretSet loaded, CancellationToken ct)
    {
        var listedNumbers = listed.Select(issue => issue.Number).ToHashSet();
        var closed = 0;
        foreach (var task in tasks.Where(task => task.State != TaskState.Closed && !listedNumbers.Contains(task.Issue)))
        {
            try
            {
                var issue = await host.GetIssueAsync(repository, task.Issue, loaded, ct);
                if ((issue is null || issue.State == IssueState.Closed) && await queue.CloseAsync(task.TaskId, ct))
                {
                    closed++;
                    Log.IssueTaskClosed(logger, task.Slug.Value, task.Issue, repository);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.IntakeIssueFailed(logger, task.Issue, repository, loaded.Redact(exception.Message));
            }
        }

        return closed;
    }

    private static string ExternalId(RepositoryId repository, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{repository.ToString().ToLowerInvariant()}#{number}");

    private static NewOutboxAction Comment(RepositoryId repository, int number, string body, string purpose) =>
        new(OutboxActionType.PostComment, new PostCommentPayload(repository, IssueTarget.Issue(number), body), purpose);
}
