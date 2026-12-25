using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports.Runs;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake.Failures;

public sealed class FailureReports(IRunEvidenceStore results, IOutboxStore outbox, ILogger<IssuePoller> logger)
{
    public async Task WriteAsync(RepositoryId repository, IReadOnlyList<IssueTask> tasks, SecretSet loaded, CancellationToken ct)
    {
        foreach (var task in tasks.Where(
            task => task is { State: TaskState.NeedsHuman, FailureReported: false, ProposalPending: false }))
        {
            await IssueGuard.RunAsync(
                logger,
                repository,
                task.Issue.Value,
                loaded,
                async () =>
                {
                    var evidence = await ReadEvidenceAsync(repository, task, loaded, ct);
                    await WriteTaskActionsAsync(task, TaskState.NeedsHuman, FailureActionsFor(repository, task, evidence), ct);
                },
                ct);
        }
    }

    internal async Task<AttemptEvidence> ReadEvidenceAsync(
        RepositoryId repository, IssueTask task, SecretSet loaded, CancellationToken ct)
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

    internal async Task WriteTaskActionsAsync(
        IssueTask task, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        var written = await outbox.EnqueueForTaskAsync(task.Key, task.Attempt, expected, actions, ct);
        if (written is OutboxWriteResult.TaskMovedOn moved)
        {
            Log.OutboxWriteSkipped(logger, task.Id.Value, moved.Current);
        }
    }

    private static IReadOnlyList<PurposedOutboxAction> FailureActionsFor(
        RepositoryId repository, IssueTask task, AttemptEvidence evidence)
    {
        var purpose = FailureComment.PurposeFor(task.StateSince);
        var target = IssueTarget.Issue(task.Issue.Value);
        return
        [
            IssueIngest.Comment(
                repository, task.Issue.Value, FailureComment.For(task.StateReason, evidence, task.ProposedSplit), purpose),
            new PurposedOutboxAction(
                OutboxActionType.AddLabels,
                new AddLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                purpose),
        ];
    }
}
