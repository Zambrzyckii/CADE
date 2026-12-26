using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Worker.Commands;

internal sealed class StopAfterSweepProvider(Func<IHostApplicationLifetime> lifetime) : ILoggerProvider
{
    internal int _sweepLogged;

    internal void Stop() => lifetime().StopApplication();

    public bool SweepLogged => Volatile.Read(ref _sweepLogged) == 1;

    public ILogger CreateLogger(string categoryName) => new StopAfterSweepLogger(this);

    public void Dispose()
    {
    }
}
