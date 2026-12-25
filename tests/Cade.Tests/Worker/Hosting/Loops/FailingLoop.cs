using System.Collections.Concurrent;
using Cade.Worker.Hosting.Loops;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Worker.Hosting.Loops;

internal sealed class FailingLoop(TimeSpan wait, ILogger logger) : PollingService("test", wait, logger)
{
    private readonly ConcurrentQueue<(bool Failed, TimeSpan Wait)> _waits = new();
    private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _ticks;

    public int Ticks => Volatile.Read(ref _ticks);

    public IReadOnlyList<(bool Failed, TimeSpan Wait)> Waits => [.. _waits];

    public Task Waiting => _waiting.Task;

    protected override Task TickAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _ticks);
        return Task.FromException(new InvalidOperationException("The tick failed."));
    }

    protected override TimeSpan WaitAfter(bool failed)
    {
        var given = base.WaitAfter(failed);
        _waits.Enqueue((failed, given));
        _waiting.TrySetResult();
        return given;
    }
}
