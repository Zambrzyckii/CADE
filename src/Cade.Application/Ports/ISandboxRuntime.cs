using Cade.Application.Sandbox;

namespace Cade.Application.Ports;

// A failure that the runtime reports is a TransientException when the runtime itself failed and an
// UnavailableException otherwise, because the machine needs an operator.
public interface ISandboxRuntime
{
    string Name { get; }

    // UnavailableException naming the build script when the image is not on the host.
    Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct);

    Task StartAsync(SandboxSpec spec, CancellationToken ct);

    IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct);

    Task<long> WaitAsync(SandboxName name, CancellationToken ct);

    Task RemoveAsync(SandboxName name, CancellationToken ct);

    // Removes every sandbox, verifier and sidecar the runtime created, running or not, and returns how many. For the
    // startup sweep, which assumes no other worker shares the runtime.
    Task<int> RemoveAllAsync(CancellationToken ct);

    // Starts the sidecar on its run network under its alias and returns once its ready command succeeds. Throws
    // UnavailableException when the image is not on the host and when the container reports unhealthy or stops. When it
    // throws, it removes the container named spec.Name, whether the create failed, was cancelled mid-flight or the
    // container never became ready. That includes a container of the same name that already existed.
    // RemoveAsync(spec.Name) removes it later.
    Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct);

    // An internal network with no route out and no address on the host, with the egress proxy attached. When attaching
    // fails it removes the network again and throws UnavailableException naming the proxy container, or
    // TransientException with the same text when the runtime itself failed.
    Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct);

    // Detaches the proxy and removes the network. A missing network is success.
    Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct);

    // Removes every run network the runtime created and returns how many. Call it after RemoveAllAsync.
    Task<int> RemoveAllNetworksAsync(CancellationToken ct);
}
