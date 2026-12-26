using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Session;

namespace Cade.Tests.Application.Sandbox.Session;

internal abstract class FakeRuntime : ISandboxRuntime
{
    public List<string> Removed { get; } = [];

    public bool RemoveTokenWasCancelled { get; private set; }

    public bool FailRemoval { get; init; }

    public string Name => "fake";

    public Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct) =>
        throw new InvalidOperationException("Nothing is resolved.");

    public abstract Task StartAsync(SandboxSpec spec, CancellationToken ct);

    public abstract IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct);

    public abstract Task<long> WaitAsync(SandboxName name, CancellationToken ct);

    public Task<int> RemoveAllAsync(CancellationToken ct) => Task.FromResult(0);

    public Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct) =>
        throw new InvalidOperationException("No sidecar is started.");

    public Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct) =>
        throw new InvalidOperationException("No network is created.");

    public Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct) =>
        throw new InvalidOperationException("No network is removed.");

    public Task<int> RemoveAllNetworksAsync(CancellationToken ct) => Task.FromResult(0);

    public Task RemoveAsync(SandboxName name, CancellationToken ct)
    {
        Removed.Add(name.Value);
        RemoveTokenWasCancelled = ct.IsCancellationRequested;
        return FailRemoval ? Task.FromException(new IOException("The Docker socket is gone.")) : Task.CompletedTask;
    }
}
