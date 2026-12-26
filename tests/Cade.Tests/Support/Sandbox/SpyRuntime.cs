using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Session;

namespace Cade.Tests.Support.Sandbox;

public sealed class SpyRuntime : ISandboxRuntime
{
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls => _calls;

    public int StartCalls => _calls.Count(c => c == nameof(StartAsync));

    public int RemovableSandboxes { get; init; }

    public int RemovableNetworks { get; init; }

    public string Name => "spy";

    public Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct) =>
        Task.FromResult(new SandboxImage(image, "sha256:spy"));

    public Task StartAsync(SandboxSpec spec, CancellationToken ct)
    {
        _calls.Add(nameof(StartAsync));
        throw new InvalidOperationException("The sandbox must not start in this test.");
    }

    public IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct)
    {
        _calls.Add(nameof(ReadOutputAsync));
        throw new InvalidOperationException("The sandbox must not be read in this test.");
    }

    public Task<long> WaitAsync(SandboxName name, CancellationToken ct)
    {
        _calls.Add(nameof(WaitAsync));
        throw new InvalidOperationException("The sandbox must not be awaited in this test.");
    }

    public Task RemoveAsync(SandboxName name, CancellationToken ct)
    {
        _calls.Add(nameof(RemoveAsync));
        throw new InvalidOperationException("The sandbox must not be removed in this test.");
    }

    public Task<int> RemoveAllAsync(CancellationToken ct)
    {
        _calls.Add(nameof(RemoveAllAsync));
        return Task.FromResult(RemovableSandboxes);
    }

    public Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct)
    {
        _calls.Add(nameof(StartSidecarAsync));
        throw new InvalidOperationException("The sidecar must not start in this test.");
    }

    public Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct)
    {
        _calls.Add(nameof(CreateNetworkAsync));
        throw new InvalidOperationException("The network must not be created in this test.");
    }

    public Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct)
    {
        _calls.Add(nameof(RemoveNetworkAsync));
        throw new InvalidOperationException("The network must not be removed in this test.");
    }

    public Task<int> RemoveAllNetworksAsync(CancellationToken ct)
    {
        _calls.Add(nameof(RemoveAllNetworksAsync));
        return Task.FromResult(RemovableNetworks);
    }
}
