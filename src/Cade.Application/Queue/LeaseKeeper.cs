using Cade.Application.Ports;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Queue;

public sealed class LeaseKeeper : IAsyncDisposable
{
    private readonly CancellationTokenSource _cancellation;
    private readonly Task _loop;
    private volatile bool _lost;

    private LeaseKeeper(ITaskQueue queue, Lease lease, TimeSpan duration, TimeSpan every, ILogger logger, CancellationToken stopping)
    {
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        Token = _cancellation.Token;
        _loop = Task.Run(() => RenewAsync(queue, lease, duration, every, logger), CancellationToken.None);
    }

    public CancellationToken Token { get; }

    public bool Lost => _lost;

    // Renews every `every` until disposed. The token is cancelled when `stopping` is cancelled or a renewal finds the
    // lease lost, which also sets Lost. Any other renewal error is logged and the next tick tries again, because the lease
    // is still held until it expires.
    public static LeaseKeeper Start(
        ITaskQueue queue, Lease lease, TimeSpan duration, TimeSpan every, ILogger logger, CancellationToken stopping) =>
        new(queue, lease, duration, every, logger, stopping);

    public async ValueTask DisposeAsync()
    {
        await _cancellation.CancelAsync();
        await _loop;
        _cancellation.Dispose();
    }

    private async Task RenewAsync(ITaskQueue queue, Lease lease, TimeSpan duration, TimeSpan every, ILogger logger)
    {
        using var timer = new PeriodicTimer(every);
        try
        {
            while (await timer.WaitForNextTickAsync(Token))
            {
                try
                {
                    await queue.RenewAsync(lease, duration, Token);
                }
                catch (LeaseLostException)
                {
                    _lost = true;
                    await _cancellation.CancelAsync();
                    return;
                }
                catch (Exception exception) when (!Token.IsCancellationRequested)
                {
                    Log.LeaseRenewalFailed(logger, lease.TaskId, exception.Message);
                }
            }
        }
        catch (Exception) when (Token.IsCancellationRequested)
        {
        }
    }
}
