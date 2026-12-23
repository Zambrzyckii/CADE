using System.Globalization;
using Cade.Application.Ports;
using Cade.Application.Tasks;
using Cade.Application.Telemetry;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Queue;

public sealed class QueueWorker(
    ITaskQueue queue, TaskPipeline pipeline, IOptions<QueueOptions> options, ILogger<QueueWorker> logger)
{
    // Claims and runs one task after another until stopping is cancelled. An attempt that throws is logged and the slot
    // goes on, so one bad task cannot stop the worker.
    public async Task RunSlotAsync(int slot, CancellationToken stopping)
    {
        var settings = options.Value;
        var holder = string.Create(CultureInfo.InvariantCulture, $"{Environment.MachineName}:{Environment.ProcessId}:{slot}");
        var lease = TimeSpan.FromSeconds(settings.LeaseSeconds);
        var renew = TimeSpan.FromSeconds(settings.RenewSeconds);
        var poll = TimeSpan.FromSeconds(settings.PollSeconds);
        while (!stopping.IsCancellationRequested)
        {
            var idle = true;
            try
            {
                if (await queue.ClaimAsync(holder, lease, stopping) is { } claim)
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
        using var scope = Tasks.Log.AttemptScope(logger, claim.Task.Spec.Id.Value, claim.Lease.Attempt);
        using var span = Spans.StartAttempt(claim.Task.Spec.Id, claim.Lease.Attempt, claim.Task.Repository);
        await using var keeper = LeaseKeeper.Start(
            queue: queue,
            lease: claim.Lease,
            duration: lease,
            every: renew,
            logger: logger,
            stopping: stopping);
        var state = await Spans.InsideAsync(span, () => pipeline.RunAsync(claim, keeper.Token), keeper.Token);
        Spans.EndAttempt(span, state);
        var result = state?.ToString() ?? "a lost lease";
        Log.AttemptEnded(logger, result);
    }
}
