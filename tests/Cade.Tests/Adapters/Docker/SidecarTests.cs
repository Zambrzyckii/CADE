using System.Globalization;
using Cade.Adapters.Local.Harness.Sidecars;
using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Verification;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Docker.DotNet;

namespace Cade.Tests.Adapters.Docker;

[Trait("Category", "Docker")]
public sealed class SidecarTests : IAsyncLifetime
{
    private const string Password = "0123456789abcdef0123456789abcdef0123456789abcdef";

    private readonly DockerClient _docker = new DockerClientBuilder().Build();
    private readonly List<SandboxName> _sidecars = [];
    private ISandboxRuntime _runtime = null!;
    private TestRunNetwork _network = null!;

    public async ValueTask InitializeAsync()
    {
        DockerTestEnvironment.Require(TestImages.Postgres, TestImages.Alpine, TestImages.Curl);
        _runtime = TestRunNetwork.NewRuntime(_docker, DockerTestEnvironment.ProxyContainer);
        _network = await TestRunNetwork.CreateAsync(_docker, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_runtime is not null)
        {
            foreach (var sidecar in _sidecars)
            {
                await _runtime.RemoveAsync(sidecar, CancellationToken.None);
            }
        }

        if (_network is not null)
        {
            await _network.DisposeAsync();
        }

        _docker.Dispose();
    }

    [Fact]
    public async Task Sidecar_is_ready_and_reachable_by_its_alias()
    {
        var spec = ClaushhSpec();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(RunEnvironment.SidecarReadyTimeout);

        await StartAsync(spec, timeout.Token);

        var probe = await NetworkProbe.RunAsync(
            _docker,
            TestImages.Curl,
            _network.Network,
            ["curl", "-s", "-o", "/dev/null", "-w", "%{time_connect}", "--max-time", "5", "telnet://postgres:5432"],
            TestContext.Current.CancellationToken);
        Assert.True(double.Parse(probe.StdOut.Trim(), CultureInfo.InvariantCulture) > 0, $"time_connect was '{probe.StdOut}'");
    }

    [Fact]
    public async Task Sidecar_data_lives_in_memory()
    {
        var spec = ClaushhSpec();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(RunEnvironment.SidecarReadyTimeout);
        await StartAsync(spec, timeout.Token);

        var inspected = await _docker.Containers.InspectContainerAsync(spec.Name.Value, TestContext.Current.CancellationToken);

        Assert.NotNull(inspected.HostConfig);
        Assert.NotNull(inspected.HostConfig.Tmpfs);
        Assert.Contains("/var/lib/postgresql/data", inspected.HostConfig.Tmpfs.Keys);
        Assert.DoesNotContain(inspected.Mounts, mount => mount.Type == "volume");
    }

    [Fact]
    public async Task Stopped_sidecar_fails_at_once_and_is_removed()
    {
        var spec = ClaushhSpec() with { Image = ImageReference.Parse(TestImages.Alpine), Ready = ["true"], Tmpfs = [] };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        var error = await Assert.ThrowsAsync<UnavailableException>(() => StartAsync(spec, timeout.Token));

        Assert.StartsWith("Sidecar postgres did not become ready: ", error.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<DockerContainerNotFoundException>(
            () => _docker.Containers.InspectContainerAsync(spec.Name.Value, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Missing_sidecar_image_is_unavailable()
    {
        var spec = ClaushhSpec() with { Image = ImageReference.Parse("cade/never-built:0") };

        var error = await Assert.ThrowsAsync<UnavailableException>(() => StartAsync(spec, TestContext.Current.CancellationToken));

        Assert.Equal(
            "Sidecar image 'cade/never-built:0' is not on this machine. Run docker pull cade/never-built:0.", error.Message);
    }

    private Task StartAsync(SidecarSpec spec, CancellationToken ct)
    {
        _sidecars.Add(spec.Name);
        return _runtime.StartSidecarAsync(spec, ct);
    }

    private SidecarSpec ClaushhSpec()
    {
        var path = Path.Combine(RepositoryRoot.Path, "harness", "projects", "claushh", "sidecars.json");
        var definition = Assert.Single(SidecarsFileParser.Parse(path, File.ReadAllText(path)));
        var run = RunId.For(
            TaskId.Parse("t" + Guid.NewGuid().ToString("N")), new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
        return new SidecarSpec(
            SandboxName.ForSidecar(run, definition.Name),
            run,
            _network.Network,
            definition.Name,
            definition.Image,
            definition.Environment.ToDictionary(
                entry => entry.Key,
                entry => entry.Value.Replace(SidecarDefinition.PasswordPlaceholder, Password, StringComparison.Ordinal)),
            definition.Ready,
            definition.Tmpfs,
            definition.Limits);
    }
}
