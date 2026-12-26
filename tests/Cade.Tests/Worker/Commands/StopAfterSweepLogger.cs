using Microsoft.Extensions.Logging;

namespace Cade.Tests.Worker.Commands;

internal sealed class StopAfterSweepLogger(StopAfterSweepProvider owner) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!formatter(state, exception).StartsWith("Startup sweep removed", StringComparison.Ordinal))
        {
            return;
        }

        Interlocked.Exchange(ref owner._sweepLogged, 1);
        owner.Stop();
    }
}
