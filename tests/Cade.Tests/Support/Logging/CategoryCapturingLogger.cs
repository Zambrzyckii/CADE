using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Support.Logging;

internal sealed class CategoryCapturingLogger(string category, ConcurrentQueue<string> entries) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        entries.Enqueue($"{logLevel} {category} {formatter(state, exception)}");
}
