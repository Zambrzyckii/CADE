using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

public sealed class IssueIngest(
    IHarness harness, HarnessPreflight preflight, ITaskQueue queue, IIssueLedger issueLedger, IOutboxStore outbox,
    ILogger<IssuePoller> logger)
{
    internal static readonly OutboxPurpose NoProjectPurpose = OutboxPurpose.For("no-project");
    internal static readonly OutboxPurpose ReadyPurpose = OutboxPurpose.For("ready");

    // No issue is queued while the read of a harness file of its repository fails, because its task would fail at its first
    // claim. The fault is the operator's and not the issue author's, so the skip logs one line, posts nothing on the issues
    // and counts no issue. Only an issue whose step finished counts in Enqueued or NotReady, so an issue whose step fails
    // counts in Issues alone.
    public async Task<(int Issues, int Enqueued, int NotReady)> IngestAsync(
        RepositoryId repository, BranchName baseBranch, IReadOnlyList<IssueSnapshot> listed, IReadOnlyList<IssueTask> tasks,
        HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        if (HarnessProblem(repository) is { } problem)
        {
            Log.IntakeHarnessBroken(logger, repository, loaded.Redact(problem));
            return (0, 0, 0);
        }

        var numbersWithTask = tasks.Select(task => task.Issue).ToHashSet();
        var ownerIssues = listed
            .Where(issue => !issue.IsPullRequest && issue.Author.Id == owner.Id)
            .OrderBy(issue => issue.Number);
        int issues = 0, enqueued = 0, notReady = 0;
        foreach (var issue in ownerIssues)
        {
            issues++;
            if (numbersWithTask.Contains(new IssueNumber(issue.Number)))
            {
                continue;
            }

            await IssueGuard.RunAsync(
                logger,
                repository,
                issue.Number,
                loaded,
                async () =>
                {
                    if (await EnqueueIssueAsync(repository, baseBranch, issue, ct))
                    {
                        enqueued++;
                    }
                    else
                    {
                        notReady++;
                    }
                },
                ct);
        }

        return (issues, enqueued, notReady);
    }

    internal static PurposedOutboxAction Comment(RepositoryId repository, int number, string body, OutboxPurpose purpose) =>
        new(OutboxActionType.PostComment, new PostCommentPayload(repository, IssueTarget.Issue(number), body), purpose);

    // A repository without a project is not checked, so that each of its issues gets the NoProject comment. Only an
    // InvalidInputException is a harness file problem, and any other exception reaches the repository guard of the poller.
    private string? HarnessProblem(RepositoryId repository)
    {
        try
        {
            if (harness.ProjectOf(repository) is not null)
            {
                preflight.Check(repository);
            }

            return null;
        }
        catch (InvalidInputException exception)
        {
            return exception.Message;
        }
    }

    // Returns true when the issue has its task, and false when it is not ready or its repository has no project.
    private async Task<bool> EnqueueIssueAsync(
        RepositoryId repository, BranchName baseBranch, IssueSnapshot issue, CancellationToken ct)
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
            problems = await TryEnqueueAsync(issueKey, repository, baseBranch, issue, id, markdown, ct);
        }

        if (problems.Count == 0)
        {
            return true;
        }

        await outbox.EnqueueForIssueAsync(issueKey, ReadinessActionsFor(repository, issue.Number, problems), ct);
        Log.IssueNotReady(logger, issue.Number, repository, problems.Count);
        return false;
    }

    // EnqueueAsync can still refuse a spec that parses, for example for a dependency that is no task. The message of the
    // refusal becomes the one problem of the issue, and no problem means that the issue has its task.
    private async Task<IReadOnlyList<string>> TryEnqueueAsync(
        IssueKey issueKey, RepositoryId repository, BranchName baseBranch, IssueSnapshot issue, TaskId id, string markdown,
        CancellationToken ct)
    {
        try
        {
            var spec = TaskSpec.Parse(id: id, markdown: markdown, source: id.Value);
            var task = NewTask.ForIssue(repository, issue.Number, spec, baseBranch, issue.Labels);
            var result = await queue.EnqueueAsync(task, ct);
            if (result.Created)
            {
                Log.IssueTaskCreated(logger, id.Value, issue.Number, repository);
                await ClearNeedsSpecAndProposedAsync(issueKey, repository, issue, ct);
            }

            return [];
        }
        catch (InvalidInputException exception)
        {
            return [exception.Message];
        }
    }

    // Both labels go in one action, because the purpose ready gives the issue one key for the removal.
    private Task ClearNeedsSpecAndProposedAsync(
        IssueKey issueKey, RepositoryId repository, IssueSnapshot issue, CancellationToken ct)
    {
        IReadOnlyList<WritableLabel> carried =
        [
            .. new[] { WritableLabel.NeedsSpec, WritableLabel.Proposed }.Where(label => issue.Labels.Contains(label.Value)),
        ];
        return carried.Count > 0
            ? outbox.EnqueueForIssueAsync(
                issueKey,
                [
                    new PurposedOutboxAction(
                        OutboxActionType.RemoveLabels,
                        new RemoveLabelsPayload(repository, IssueTarget.Issue(issue.Number), carried),
                        ReadyPurpose),
                ],
                ct)
            : Task.CompletedTask;
    }

    private static IReadOnlyList<PurposedOutboxAction> ReadinessActionsFor(
        RepositoryId repository, int number, IReadOnlyList<string> problems)
    {
        var purpose = ReadinessComment.PurposeFor(problems);
        return
        [
            Comment(repository, number, ReadinessComment.For(problems), purpose),
            new PurposedOutboxAction(
                OutboxActionType.AddLabels,
                new AddLabelsPayload(repository, IssueTarget.Issue(number), [WritableLabel.NeedsSpec]),
                purpose),
        ];
    }
}
