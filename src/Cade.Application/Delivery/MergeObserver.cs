using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Tasks;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Delivery;

public sealed class MergeObserver(
    IDeliveryLedger deliveryLedger, IOutboxStore outbox, IRepositoryHost host, ISecretStore secrets,
    EpicLifecycle epics, ReviewRounds reviewRounds, ILogger<MergeObserver> logger)
{
    internal static readonly OutboxPurpose FinishedPurpose = OutboxPurpose.For("finished");

    public async Task<int> ObserveOnceAsync(CancellationToken ct)
    {
        var recorded = await ObserveDeliveriesAsync(ct);
        await ObserveEpicsAsync(ct);
        await reviewRounds.ObserveAsync(ct);
        foreach (var blocked in await deliveryLedger.ParkBlockedTasksAsync(ct))
        {
            Log.DependentNeedsHuman(logger, blocked.Id.Value, blocked.Dependency.Value);
        }

        return recorded;
    }

    private async Task<int> ObserveDeliveriesAsync(CancellationToken ct)
    {
        var deliveries = await deliveryLedger.OpenDeliveriesAsync(ct);
        if (deliveries.Count == 0)
        {
            return 0;
        }

        var loaded = secrets.Read();
        var recorded = 0;
        foreach (var delivery in deliveries)
        {
            try
            {
                var state = await host.PullRequestSnapshotAsync(delivery.Repository, delivery.PullRequestNumber, loaded, ct);
                if (state.State == PullRequestState.Open)
                {
                    await RepairAwaitingLabelAsync(delivery, state, ct);
                    continue;
                }

                await deliveryLedger.RecordPullRequestStateAsync(delivery.TaskKey, state, [FinishedActionFor(delivery)], ct);
                recorded++;
                Log.PullRequestFinished(logger, delivery.PullRequestNumber.Value, delivery.Task.Value, state.State);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.PullRequestObservationFailed(
                    logger, delivery.PullRequestNumber.Value, delivery.Task.Value, loaded.Redact(exception.Message));
            }
        }

        return recorded;
    }

    private async Task ObserveEpicsAsync(CancellationToken ct)
    {
        try
        {
            await epics.ObserveAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var redact = SecretRedaction.For(secrets, SecretRedaction.WithheldReason);
            Log.EpicObservationFailed(logger, redact(exception.Message));
        }
    }

    private static NewOutboxAction FinishedActionFor(OpenDelivery delivery) => new(
        OutboxActionType.RemoveLabels,
        new RemoveLabelsPayload(
            delivery.Repository, IssueTarget.Issue(delivery.PullRequestNumber.Value), [WritableLabel.AwaitingOwner]),
        FinishedPurpose);

    // The labels come from the read above and the state from the delivery list, so the outbox call checks the state again
    // under the row lock and writes nothing for a task that has moved on. The purpose holds the state_since of the state
    // that was read, so a repair runs at most once per waiting period.
    private async Task RepairAwaitingLabelAsync(OpenDelivery delivery, PullRequestSnapshot state, CancellationToken ct)
    {
        if (!LabelRepair.Applies(delivery.State))
        {
            return;
        }

        var carries = state.Labels.Contains(AgentLabels.AwaitingOwner);
        var target = IssueTarget.Issue(delivery.PullRequestNumber.Value);
        PurposedOutboxAction? repair = (delivery.State, carries) switch
        {
            (TaskState.Delivered, false) => new PurposedOutboxAction(
                OutboxActionType.AddLabels,
                new AddLabelsPayload(delivery.Repository, target, [WritableLabel.AwaitingOwner]),
                LabelRepair.Purpose("restore-pr", delivery.StateSince)),
            (not TaskState.Delivered, true) => new PurposedOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(delivery.Repository, target, [WritableLabel.AwaitingOwner]),
                LabelRepair.Purpose("clear-pr", delivery.StateSince)),
            _ => null,
        };

        if (repair is not null)
        {
            var written = await outbox.EnqueueForTaskAsync(delivery.TaskKey, delivery.Attempt, delivery.State, [repair], ct);
            if (written is OutboxWriteResult.TaskMovedOn moved)
            {
                Log.OutboxWriteSkipped(logger, delivery.Task.Value, moved.Current);
            }
        }
    }
}
