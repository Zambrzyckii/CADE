using Cade.Application.Sandbox;

namespace Cade.Application.Ports;

/// <summary>
/// A failure that the runtime reports is a TransientException when the runtime itself failed.
/// Otherwise it is an UnavailableException, because the machine needs an operator.
/// </summary>
public interface ISandboxRuntime
{
    string Name { get; }

    /// <summary>Throws UnavailableException naming the build script when the image is not on the host.</summary>
    Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct);

    Task StartAsync(SandboxSpec spec, CancellationToken ct);

    IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct);

    Task<long> WaitAsync(SandboxName name, CancellationToken ct);

    Task RemoveAsync(SandboxName name, CancellationToken ct);

    /// <summary>
    /// Removes every sandbox, verifier and sidecar the runtime created, running or not, and returns how many.
    /// It assumes that no other worker shares the runtime.
    /// </summary>
    Task<int> RemoveAllAsync(CancellationToken ct);

    /// <summary>
    /// Starts the sidecar on its run network under its alias and returns once its ready command succeeds.
    /// Throws UnavailableException when the image is not on the host and when the container reports unhealthy or stops.
    /// When it throws or is cancelled, it removes the container named spec.Name, also one that existed before the call.
    /// A started sidecar is removed with <see cref="RemoveAsync"/> under spec.Name.
    /// </summary>
    Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct);

    /// <summary>
    /// An internal network with no route out and no address on the host, with the egress proxy attached.
    /// When attaching fails, it removes the network again and throws UnavailableException naming the proxy container.
    /// It throws TransientException with the same text when the runtime itself failed.
    /// </summary>
    Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct);

    /// <summary>A missing network is success.</summary>
    Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct);

    /// <summary>Returns how many run networks of the runtime it removed. Call it after <see cref="RemoveAllAsync"/>.</summary>
    Task<int> RemoveAllNetworksAsync(CancellationToken ct);
}
