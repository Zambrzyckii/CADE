using Cade.Adapters.Docker;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Docker.DotNet;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Support;

public sealed class TestRunNetwork : IAsyncDisposable
{
    private readonly ISandboxRuntime _runtime;

    private TestRunNetwork(ISandboxRuntime runtime, RunNetworkName network)
    {
        _runtime = runtime;
        Network = network;
    }

    public RunNetworkName Network { get; }

    public static async Task<TestRunNetwork> CreateAsync(IDockerClient docker, CancellationToken ct)
    {
        var runtime = NewRuntime(docker, DockerTestEnvironment.ProxyContainer);
        var network = NewName();
        await runtime.CreateNetworkAsync(network, ct);
        return new TestRunNetwork(runtime, network);
    }

    public static ISandboxRuntime NewRuntime(IDockerClient docker, string proxyContainer) =>
        new DockerSandboxRuntime(docker, Options.Create(new DockerSandboxOptions
        {
            Network = DockerTestEnvironment.SandboxNetwork,
            ProxyUrl = "http://cade-proxy:3128",
            ProxyContainer = proxyContainer,
        }));

    public static RunNetworkName NewName() =>
        RunNetworkName.For(RunId.For(
            TaskId.Parse("t" + Guid.NewGuid().ToString("N")), new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero)));

    public async ValueTask DisposeAsync() => await _runtime.RemoveNetworkAsync(Network, CancellationToken.None);
}
