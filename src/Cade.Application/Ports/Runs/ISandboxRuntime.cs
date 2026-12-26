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

    /// <summary>It assumes that no other worker shares the runtime.</summary>
    Task<int> RemoveAllAsync(CancellationToken ct);

    /// <summary>
    /// When it throws or is cancelled, it removes the container named spec.Name, also one that existed before the call.
    /// </summary>
    Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct);

    Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct);

    Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct);

    /// <summary>Call it after <see cref="RemoveAllAsync"/>, because a network with a container attached is not removed.</summary>
    Task<int> RemoveAllNetworksAsync(CancellationToken ct);
}
