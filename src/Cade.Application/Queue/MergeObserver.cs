using Cade.Application.Ports;
using Cade.Domain.Repositories;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Queue;

public sealed class MergeObserver(ITaskQueue queue, IRepositoryHost host, ISecretStore secrets, ILogger<MergeObserver> logger)
{
    public async Task<int> ObserveOnceAsync(CancellationToken ct)
    {
        var recorded = await ObserveDeliveriesAsync(ct);
        foreach (var blocked in await queue.ParkBlockedTasksAsync(ct))
        {
            Log.DependentNeedsHuman(logger, blocked.Task.Value, blocked.Dependency.Value);
        }

        return recorded;
    }

    private async Task<int> ObserveDeliveriesAsync(CancellationToken ct)
    {
        var deliveries = await queue.OpenDeliveriesAsync(ct);
        if (deliveries.Count == 0)
        {
            return 0;
        }

        var loaded = secrets.Load();
        var recorded = 0;
        foreach (var delivery in deliveries)
        {
            try
            {
                var state = await host.GetPullRequestStateAsync(delivery.Repository, delivery.PullRequestNumber, loaded, ct);
                if (state.Status == PullRequestStatus.Open)
                {
                    continue;
                }

                var moved = await queue.RecordPullRequestStateAsync(delivery.TaskId, state, ct);
                recorded++;
                Log.PullRequestFinished(logger, delivery.PullRequestNumber, delivery.Task.Value, state.Status);
                foreach (var dependent in moved)
                {
                    Log.DependentNeedsHuman(logger, dependent.Value, delivery.Task.Value);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.PullRequestObservationFailed(logger, delivery.PullRequestNumber, delivery.Task.Value, loaded.Redact(exception.Message));
            }
        }

        return recorded;
    }
}
