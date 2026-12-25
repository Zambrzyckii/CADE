using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Support.Logging;

public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _entries = new();

    public IReadOnlyCollection<string> Entries => _entries;

    public ILogger CreateLogger(string categoryName) => new CategoryCapturingLogger(categoryName, _entries);

    public void Dispose()
    {
    }
}
