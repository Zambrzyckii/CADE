using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Session;
using Cade.Domain.Errors;

namespace Cade.Tests.Worker.Commands;

internal sealed class FailingSweepRuntime(Exception? failure = null) : ISandboxRuntime
{
    public string Name => "failing";

    public Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task StartAsync(SandboxSpec spec, CancellationToken ct) => throw new NotSupportedException();

    public IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<long> WaitAsync(SandboxName name, CancellationToken ct) => throw new NotSupportedException();

    public Task RemoveAsync(SandboxName name, CancellationToken ct) => throw new NotSupportedException();

    public Task<int> RemoveAllAsync(CancellationToken ct) =>
        throw (failure ?? new InvalidInputException("The sandboxes cannot be listed."));

    public Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct) => throw new NotSupportedException();

    public Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct) => throw new NotSupportedException();

    public Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct) => throw new NotSupportedException();

    public Task<int> RemoveAllNetworksAsync(CancellationToken ct) => throw new NotSupportedException();
}
