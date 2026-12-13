using Cade.Application.Sandbox;

namespace Cade.Application.Ports;

public interface ISandboxRuntime
{
    string Name { get; }

    Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct);

    Task StartAsync(SandboxSpec spec, CancellationToken ct);

    IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct);

    Task<long> WaitAsync(SandboxName name, CancellationToken ct);

    Task RemoveAsync(SandboxName name, CancellationToken ct);

    // Removes every sandbox the runtime created, running or not, and returns how many. For the startup sweep, which
    // assumes no other worker shares the runtime.
    Task<int> RemoveAllAsync(CancellationToken ct);
}
