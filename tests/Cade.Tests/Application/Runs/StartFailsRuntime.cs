using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Session;

namespace Cade.Tests.Application.Runs;

internal sealed class StartFailsRuntime(Exception failure) : ISandboxRuntime
{
    public string Name => "start-fails";

    public Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct) =>
        Task.FromResult(new SandboxImage(image, "sha256:start-fails"));

    public Task StartAsync(SandboxSpec spec, CancellationToken ct) => Task.FromException(failure);

    public IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct) =>
        throw new InvalidOperationException("The sandbox never started.");

    public Task<long> WaitAsync(SandboxName name, CancellationToken ct) =>
        throw new InvalidOperationException("The sandbox never started.");

    public Task RemoveAsync(SandboxName name, CancellationToken ct) => Task.CompletedTask;

    public Task<int> RemoveAllAsync(CancellationToken ct) => Task.FromResult(0);

    public Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct) =>
        throw new InvalidOperationException("The sandbox never started.");

    public Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct) => Task.CompletedTask;

    public Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct) => Task.CompletedTask;

    public Task<int> RemoveAllNetworksAsync(CancellationToken ct) => Task.FromResult(0);
}
