using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

public sealed class FailureReports(IRunEvidenceStore results, IOutboxStore outbox, ILogger<IssuePoller> logger)
{
    // One report for each waiting period of a task in needs_human. The key holds the attempt and the state_since, so a
    // task that fails again is reported again and a repeated pass writes nothing. A task whose proposed epic is not filed
    // yet waits for a later pass, so that its report can name the issue.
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

    // A stored document that no longer passes the domain checks must not keep the owner without a report or an answer, so
    // the evidence falls back to empty. The report then holds the state reason alone, and an answer the text that the
    // question was not recorded. Any other failure, such as a lost connection, fails the step and is retried.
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
