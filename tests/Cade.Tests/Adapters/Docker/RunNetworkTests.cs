using System.Globalization;
using System.Reflection;
using Cade.Adapters.Docker;
using Cade.Application.Sandbox.Environments;
using Cade.Domain.Errors;
using Docker.DotNet;
using Docker.DotNet.Models;

namespace Cade.Tests.Adapters.Docker;

[Trait("Category", "Docker")]
public sealed class RunNetworkTests : IAsyncLifetime
{
    private static readonly string[] BlockedExitCodes = ["7", "28"];

    private readonly DockerClient _docker = new DockerClientBuilder().Build();
    private readonly List<TestRunNetwork> _networks = [];

    public ValueTask InitializeAsync()
    {
        DockerTestEnvironment.Require(TestImages.Alpine, TestImages.Curl);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var network in _networks)
        {
            await network.DisposeAsync();
        }

        _docker.Dispose();
    }

    [Fact]
    public async Task Created_network_matches_the_parameters_and_holds_the_proxy()
    {
        var network = await NewNetworkAsync();

        var inspected = await _docker.Networks.InspectNetworkAsync(network.Network.Value, TestContext.Current.CancellationToken);

        Assert.True(inspected.Internal);
        Assert.Equal("isolated", inspected.Options[DockerRunNetworks.GatewayModeOption]);
        Assert.Equal(DockerRunNetworks.Role, inspected.Labels[DockerContainerFactory.RoleLabel]);
        Assert.Contains(inspected.Containers.Values, endpoint => endpoint.Name == DockerTestEnvironment.ProxyContainer);
    }

    [Fact]
    public async Task Sandbox_reaches_the_proxy_on_its_run_network()
    {
        var network = await NewNetworkAsync();

        var result = await Curl(network.Network, "http://cade-proxy:3128", maxSeconds: 5);

        Assert.True(TimeConnect(result) > 0, $"time_connect was '{result.StdOut}'");
    }

    [Fact]
    public async Task Runs_on_different_networks_cannot_reach_each_other()
    {
        var first = await NewNetworkAsync();
        var second = await NewNetworkAsync();
        await using var listener = await NetworkProbe.StartAsync(
            _docker, TestImages.Alpine, second.Network, ["nc", "-lk", "-p", "8080", "-e", "/bin/true"],
            TestContext.Current.CancellationToken);
        var address = await listener.AddressOnAsync(second.Network, TestContext.Current.CancellationToken);
        var target = $"telnet://{address}:8080";

        var control = await Curl(second.Network, target, maxSeconds: 3);
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (TimeConnect(control) <= 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(500, TestContext.Current.CancellationToken);
            control = await Curl(second.Network, target, maxSeconds: 3);
        }

        Assert.True(
            TimeConnect(control) > 0, $"The listener did not answer on its own network, time_connect was '{control.StdOut}'");
        var blocked = await Curl(first.Network, target, maxSeconds: 3);
        Assert.Equal(0, TimeConnect(blocked));
        Assert.Contains(blocked.ExitCode.ToString(CultureInfo.InvariantCulture), BlockedExitCodes);
    }

    [Fact]
    public async Task Direct_route_out_is_blocked()
    {
        var network = await NewNetworkAsync();

        var result = await Curl(network.Network, "https://1.1.1.1", maxSeconds: 5);

        Assert.Contains(result.ExitCode.ToString(CultureInfo.InvariantCulture), BlockedExitCodes);
    }

    [Fact]
    public async Task Remove_detaches_the_proxy_and_can_repeat()
    {
        var runtime = TestRunNetwork.NewRuntime(_docker, DockerTestEnvironment.ProxyContainer);
        var network = TestRunNetwork.NewName();
        await runtime.CreateNetworkAsync(network, TestContext.Current.CancellationToken);

        await runtime.RemoveNetworkAsync(network, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<DockerNetworkNotFoundException>(
            () => _docker.Networks.InspectNetworkAsync(network.Value, TestContext.Current.CancellationToken));
        var proxy = await _docker.Containers.InspectContainerAsync(
            DockerTestEnvironment.ProxyContainer, TestContext.Current.CancellationToken);
        Assert.NotNull(proxy.NetworkSettings);
        Assert.DoesNotContain(network.Value, proxy.NetworkSettings.Networks.Keys);
        await runtime.RemoveNetworkAsync(network, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Missing_proxy_leaves_no_network()
    {
        var runtime = TestRunNetwork.NewRuntime(_docker, "cade-no-such-proxy");
        var network = TestRunNetwork.NewName();

        var error = await Assert.ThrowsAsync<UnavailableException>(
            () => runtime.CreateNetworkAsync(network, TestContext.Current.CancellationToken));

        Assert.Contains("cade-no-such-proxy", error.Message);
        Assert.Contains("docker compose", error.Message);
        await Assert.ThrowsAsync<DockerNetworkNotFoundException>(
            () => _docker.Networks.InspectNetworkAsync(network.Value, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Transport_error_while_connecting_the_proxy_leaves_no_network()
    {
        var networks = DispatchProxy.Create<INetworkOperations, ConnectFailsProxy>();
        ((ConnectFailsProxy)networks).Inner = _docker.Networks;
        var client = DispatchProxy.Create<IDockerClient, NetworksReplacedProxy>();
        ((NetworksReplacedProxy)client).Inner = _docker;
        ((NetworksReplacedProxy)client).Networks = networks;
        var runtime = TestRunNetwork.NewRuntime(client, DockerTestEnvironment.ProxyContainer);
        var network = TestRunNetwork.NewName();
        try
        {
            await Assert.ThrowsAsync<HttpRequestException>(
                () => runtime.CreateNetworkAsync(network, TestContext.Current.CancellationToken));

            await Assert.ThrowsAsync<DockerNetworkNotFoundException>(
                () => _docker.Networks.InspectNetworkAsync(network.Value, TestContext.Current.CancellationToken));
        }
        finally
        {
            await TestRunNetwork.NewRuntime(_docker, DockerTestEnvironment.ProxyContainer)
                .RemoveNetworkAsync(network, CancellationToken.None);
        }
    }

    private async Task<TestRunNetwork> NewNetworkAsync()
    {
        var network = await TestRunNetwork.CreateAsync(_docker, TestContext.Current.CancellationToken);
        _networks.Add(network);
        return network;
    }

    private Task<ProbeResult> Curl(RunNetworkName network, string url, int maxSeconds) =>
        NetworkProbe.RunAsync(
            _docker,
            TestImages.Curl,
            network,
            ["curl", "-s", "-o", "/dev/null", "-w", "%{time_connect}", "--max-time",
                maxSeconds.ToString(CultureInfo.InvariantCulture), url],
            TestContext.Current.CancellationToken);

    private static double TimeConnect(ProbeResult result) =>
        double.Parse(result.StdOut.Trim(), CultureInfo.InvariantCulture);

    public class ConnectFailsProxy : DispatchProxy
    {
        public INetworkOperations Inner { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == nameof(INetworkOperations.ConnectNetworkAsync)
                ? Task.FromException(new HttpRequestException("connection to the daemon was lost"))
                : targetMethod.Invoke(Inner, args);
    }

    public class NetworksReplacedProxy : DispatchProxy
    {
        public IDockerClient Inner { get; set; } = null!;

        public INetworkOperations Networks { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == "get_" + nameof(IDockerClient.Networks) ? Networks : targetMethod.Invoke(Inner, args);
    }
}
