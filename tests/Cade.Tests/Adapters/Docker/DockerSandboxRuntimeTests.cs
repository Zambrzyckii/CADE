using System.Globalization;
using Cade.Adapters.Docker;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Sandbox.Session;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Docker.DotNet;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Docker;

[Trait("Category", "Docker")]
public sealed class DockerSandboxRuntimeTests : IAsyncLifetime
{
    private const long Memory = 536870912;

    private readonly DockerClient _docker = new DockerClientBuilder().Build();
    private TestRunNetwork _network = null!;

    public async ValueTask InitializeAsync()
    {
        DockerTestEnvironment.Require();
        _network = await TestRunNetwork.CreateAsync(_docker, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_network is not null)
        {
            await _network.DisposeAsync();
        }

        _docker.Dispose();
    }

    [Fact]
    public async Task Runs_command_and_streams_stdout_and_stderr_lines()
    {
        DockerTestEnvironment.Require(TestImages.Alpine);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);
        var spec = NewSpec(TestImages.Alpine, ["sh", "-c", "echo one; echo two; echo err >&2"], workspace.Path);
        try
        {
            await runtime.StartAsync(spec, CancellationToken.None);
            var lines = await ReadAll(runtime, spec.Name);
            var exit = await runtime.WaitAsync(spec.Name, CancellationToken.None);

            Assert.Equal(["one", "two"], lines.Where(l => l.Channel == OutputChannel.StdOut).Select(l => l.Text));
            Assert.Equal(["err"], lines.Where(l => l.Channel == OutputChannel.StdErr).Select(l => l.Text));
            Assert.Equal(0, exit);
        }
        finally
        {
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Runs_with_given_limits_and_never_as_root()
    {
        DockerTestEnvironment.Require(TestImages.Sandbox);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);
        var spec = NewSpec(TestImages.Sandbox, ["id", "-u"], workspace.Path) with { Limits = new ResourceLimits(Memory, 1) };
        try
        {
            await runtime.StartAsync(spec, CancellationToken.None);
            var lines = await ReadAll(runtime, spec.Name);
            await runtime.WaitAsync(spec.Name, CancellationToken.None);
            var inspect = await docker.Containers.InspectContainerAsync(spec.Name.Value, TestContext.Current.CancellationToken);

            Assert.Equal(
                [HostIds.Uid.ToString(CultureInfo.InvariantCulture)],
                lines.Where(l => l.Channel == OutputChannel.StdOut).Select(l => l.Text));
            Assert.NotNull(inspect.HostConfig);
            Assert.Equal(Memory, inspect.HostConfig.Memory);
            Assert.Equal(1_000_000_000, inspect.HostConfig.NanoCPUs);
        }
        finally
        {
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Mounts_workspace_writable_and_harness_read_only()
    {
        DockerTestEnvironment.Require(TestImages.Alpine);
        using var workspace = new TempDir();
        using var harness = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);
        var spec = NewSpec(TestImages.Alpine, ["sh", "-c", "echo hi > /workspace/out.txt && touch /harness/x"], workspace.Path)
            with { Harness = HarnessLocation.Parse(harness.Path) };
        try
        {
            await runtime.StartAsync(spec, CancellationToken.None);
            await ReadAll(runtime, spec.Name);
            var exit = await runtime.WaitAsync(spec.Name, CancellationToken.None);

            Assert.Equal("hi\n", File.ReadAllText(Path.Combine(workspace.Path, "out.txt")));
            Assert.NotEqual(0, exit);
            Assert.False(File.Exists(Path.Combine(harness.Path, "x")));
        }
        finally
        {
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Applies_labels_and_name()
    {
        DockerTestEnvironment.Require(TestImages.Alpine);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);
        var spec = NewSpec(TestImages.Alpine, ["true"], workspace.Path);
        try
        {
            await runtime.StartAsync(spec, CancellationToken.None);
            await runtime.WaitAsync(spec.Name, CancellationToken.None);
            var inspect = await docker.Containers.InspectContainerAsync(spec.Name.Value, TestContext.Current.CancellationToken);

            Assert.Equal("/" + spec.Name.Value, inspect.Name);
            Assert.NotNull(inspect.Config);
            Assert.Equal(spec.Run.Value, inspect.Config.Labels["cade.run-id"]);
            Assert.Equal("agent", inspect.Config.Labels["cade.role"]);
        }
        finally
        {
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Remove_stops_a_running_container_and_can_repeat()
    {
        DockerTestEnvironment.Require(TestImages.Alpine);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);
        var spec = NewSpec(TestImages.Alpine, ["sleep", "300"], workspace.Path);
        try
        {
            await runtime.StartAsync(spec, CancellationToken.None);

            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);

            await Assert.ThrowsAsync<DockerContainerNotFoundException>(
                () => docker.Containers.InspectContainerAsync(spec.Name.Value, TestContext.Current.CancellationToken));
        }
        finally
        {
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Remove_deletes_the_anonymous_volume_of_the_container()
    {
        DockerTestEnvironment.Require(TestImages.Postgres);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);
        var spec = NewSpec(TestImages.Postgres, ["true"], workspace.Path);
        try
        {
            await runtime.StartAsync(spec, CancellationToken.None);
            await runtime.WaitAsync(spec.Name, CancellationToken.None);
            var inspect = await docker.Containers.InspectContainerAsync(spec.Name.Value, TestContext.Current.CancellationToken);
            var volume = Assert.Single(inspect.Mounts, mount => mount.Type == "volume").Name;

            await runtime.RemoveAsync(spec.Name, CancellationToken.None);

            var volumes = await docker.Volumes.ListAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain(volumes.Volumes ?? [], listed => listed.Name == volume);
        }
        finally
        {
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Failed_start_removes_the_created_container()
    {
        DockerTestEnvironment.Require(TestImages.Alpine);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);
        var spec = NewSpec(TestImages.Alpine, ["true"], workspace.Path) with { Network = TestRunNetwork.NewName() };
        try
        {
            await Assert.ThrowsAnyAsync<EnvironmentException>(() => runtime.StartAsync(spec, CancellationToken.None));

            await Assert.ThrowsAsync<DockerContainerNotFoundException>(
                () => docker.Containers.InspectContainerAsync(spec.Name.Value, TestContext.Current.CancellationToken));
        }
        finally
        {
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Container_has_no_swap_an_init_process_and_the_sandbox_network()
    {
        DockerTestEnvironment.Require(TestImages.Alpine);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);
        var spec = NewSpec(TestImages.Alpine, ["true"], workspace.Path);
        try
        {
            await runtime.StartAsync(spec, CancellationToken.None);
            await runtime.WaitAsync(spec.Name, CancellationToken.None);
            var inspect = await docker.Containers.InspectContainerAsync(spec.Name.Value, TestContext.Current.CancellationToken);

            Assert.NotNull(inspect.HostConfig);
            Assert.Equal(inspect.HostConfig.Memory, inspect.HostConfig.MemorySwap);
            Assert.True(inspect.HostConfig.Init);
            Assert.Equal(_network.Network.Value, inspect.HostConfig.NetworkMode);
        }
        finally
        {
            await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Resolve_returns_the_local_image_id()
    {
        DockerTestEnvironment.Require(TestImages.Alpine);
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);

        var resolved = await runtime.ResolveImageAsync(ImageReference.Parse(TestImages.Alpine), CancellationToken.None);

        var inspected = await docker.Images.InspectImageAsync(TestImages.Alpine, TestContext.Current.CancellationToken);
        Assert.Equal(inspected.ID, resolved.Id);
        Assert.Equal(TestImages.Alpine, resolved.Reference.Value);
    }

    [Fact]
    public async Task Image_that_was_never_built_is_unavailable()
    {
        DockerTestEnvironment.Require();
        using var docker = new DockerClientBuilder().Build();
        var runtime = NewRuntime(docker);

        var error = await Assert.ThrowsAsync<UnavailableException>(
            () => runtime.ResolveImageAsync(ImageReference.Parse("cade/never-built:0"), CancellationToken.None));

        Assert.Equal("Sandbox image 'cade/never-built:0' is not built. Run scripts/build-sandbox-image.sh.", error.Message);
    }

    private static DockerSandboxRuntime NewRuntime(IDockerClient docker) =>
        new(docker, Options.Create(new DockerSandboxOptions { ProxyUrl = "http://cade-proxy:3128" }));

    private SandboxSpec NewSpec(string image, IReadOnlyList<string> command, string workspace)
    {
        var run = RunId.For(
            TaskId.Parse("t" + Guid.NewGuid().ToString("N")), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));
        return new SandboxSpec(
            SandboxName.For(run),
            run,
            ImageReference.Parse(image),
            new SandboxCommand(command, new Dictionary<string, string>()),
            WorkspaceLocation.Parse(workspace),
            null,
            new ResourceLimits(Memory, 1),
            _network.Network,
            SandboxRole.Agent);
    }

    private static async Task<List<OutputLine>> ReadAll(DockerSandboxRuntime runtime, SandboxName name)
    {
        var lines = new List<OutputLine>();
        await foreach (var line in runtime.ReadOutputAsync(name, CancellationToken.None))
        {
            lines.Add(line);
        }

        return lines;
    }
}
