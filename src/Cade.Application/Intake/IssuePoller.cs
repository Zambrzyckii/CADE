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
    ISecretStore secrets,
    ILogger<IssuePoller> logger)
{
    private const string NoProjectPurpose = "no-project";
    private const string ReadyPurpose = "ready";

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
        return new IntakeReport(issues, enqueued, notReady, closed);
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
