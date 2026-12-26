using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Session;

namespace Cade.Application.Ports.Runs;

public interface ISandboxRuntime
{
    string Name { get; }

    Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct);

    Task StartAsync(SandboxSpec spec, CancellationToken ct);

    IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct);

    Task<long> WaitAsync(SandboxName name, CancellationToken ct);

    Task RemoveAsync(SandboxName name, CancellationToken ct);

    // It assumes that no other worker shares the runtime.
    Task<int> RemoveAllAsync(CancellationToken ct);

    // When it throws or is cancelled, it removes the container named spec.Name, also one that existed before the call.
    Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct);

    Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct);

    Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct);

    // Call it after RemoveAllAsync, because a network with a container attached is not removed.
    Task<int> RemoveAllNetworksAsync(CancellationToken ct);
}
