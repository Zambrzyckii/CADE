using Cade.Application.Ports;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Queue;

public sealed class LeaseKeeper : IAsyncDisposable
{
    private readonly CancellationTokenSource _cancellation;
    private readonly CancellationTokenSource _renewal = new();
    private readonly Task _loop;
    private volatile bool _lost;

    private LeaseKeeper(
        ITaskQueue queue, Lease lease, TimeSpan duration, TimeSpan every, ILogger logger, CancellationToken stopping)
    {
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        Token = _cancellation.Token;
        _loop = Task.Run(() => RenewAsync(queue, lease, duration, every, logger), CancellationToken.None);
    }

    public CancellationToken Token { get; }

    public bool Lost => _lost;

    /// <summary>
    /// Renews until disposed, also after stopping is cancelled, because the task is handed back under a live lease.
    /// <see cref="Token"/> is cancelled with stopping, or when a renewal finds the lease lost.
    /// A lost lease also sets <see cref="Lost"/> and ends the renewals.
    /// Any other renewal error is logged and the next tick tries again, because the lease is held until it expires.
    /// </summary>
    public static LeaseKeeper Start(
        ITaskQueue queue, Lease lease, TimeSpan duration, TimeSpan every, ILogger logger, CancellationToken stopping) =>
        new(queue: queue, lease: lease, duration: duration, every: every, logger: logger, stopping: stopping);

    public async ValueTask DisposeAsync()
    {
        await _renewal.CancelAsync();
        await _loop;
        _renewal.Dispose();
        _cancellation.Dispose();
    }

    private async Task RenewAsync(ITaskQueue queue, Lease lease, TimeSpan duration, TimeSpan every, ILogger logger)
    {
        using var timer = new PeriodicTimer(every);
        try
        {
            while (await timer.WaitForNextTickAsync(_renewal.Token))
            {
                try
                {
                    await queue.RenewAsync(lease, duration, _renewal.Token);
                }
                catch (LeaseLostException)
                {
                    _lost = true;
                    await _cancellation.CancelAsync();
                    return;
                }
                catch (Exception exception) when (!_renewal.IsCancellationRequested)
                {
                    Log.LeaseRenewalFailed(logger, lease.TaskKey, exception.Message);
                }
            }
        }
        catch (Exception) when (_renewal.IsCancellationRequested)
        {
        }
    }
}
