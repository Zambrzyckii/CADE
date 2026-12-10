using Apss.Worker.Sandbox;

namespace Apss.Tests.Support;

public sealed class SpyRuntime : ISandboxRuntime
{
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls => _calls;

    public int StartCalls => _calls.Count(c => c == nameof(StartAsync));

    public Task<SandboxHandle> StartAsync(SandboxSpec spec, CancellationToken ct)
    {
        _calls.Add(nameof(StartAsync));
        throw new InvalidOperationException("The sandbox must not start in this test.");
    }

    public IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxHandle handle, CancellationToken ct)
    {
        _calls.Add(nameof(ReadOutputAsync));
        throw new InvalidOperationException("The sandbox must not be read in this test.");
    }

    public Task<SandboxExit> WaitAsync(SandboxHandle handle, CancellationToken ct)
    {
        _calls.Add(nameof(WaitAsync));
        throw new InvalidOperationException("The sandbox must not be awaited in this test.");
    }

    public Task RemoveAsync(SandboxHandle handle, CancellationToken ct)
    {
        _calls.Add(nameof(RemoveAsync));
        throw new InvalidOperationException("The sandbox must not be removed in this test.");
    }
}
