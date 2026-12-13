using System.Globalization;
using Cade.Application.Ports;
using Cade.Application.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Queue;

public sealed class QueueWorker(ITaskQueue queue, TaskPipeline pipeline, IOptions<QueueOptions> options, ILogger<QueueWorker> logger)
{
    // Claims and runs one task after another until stopping is cancelled. An attempt that throws is logged and the slot
    // goes on, so one bad task cannot stop the worker.
    public async Task RunSlotAsync(int slot, CancellationToken stopping)
    {
        var settings = options.Value;
        var owner = string.Create(CultureInfo.InvariantCulture, $"{Environment.MachineName}:{Environment.ProcessId}:{slot}");
        var lease = TimeSpan.FromSeconds(settings.LeaseSeconds);
        var renew = TimeSpan.FromSeconds(settings.RenewSeconds);
        var poll = TimeSpan.FromSeconds(settings.PollSeconds);
        while (!stopping.IsCancellationRequested)
        {
            var idle = true;
            try
            {
                if (await queue.ClaimAsync(owner, lease, stopping) is { } claim)
                {
                    await RunAttemptAsync(claim, lease, renew, stopping);
                    idle = false;
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                Log.QueueSlotFailed(logger, slot, exception);
            }

            if (idle)
            {
                await Task.Delay(poll, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task RunAttemptAsync(Claim claim, TimeSpan lease, TimeSpan renew, CancellationToken stopping)
    {
        using var scope = logger.BeginScope(
            new Dictionary<string, object> { ["TaskId"] = claim.Task.Spec.Id.Value, ["Attempt"] = claim.Lease.Attempt });
        await using var keeper = LeaseKeeper.Start(queue, claim.Lease, lease, renew, logger, stopping);
        var state = await pipeline.RunAsync(claim, keeper.Token);
        var result = state?.ToString() ?? "a lost lease";
        Log.AttemptEnded(logger, result);
    }
}
