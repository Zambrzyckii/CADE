using Apss.Worker.Sandbox;
using Docker.DotNet;

namespace Apss.Tests.Sandbox;

[Trait("Category", "Docker")]
public sealed class DockerSandboxRuntimeTests
{
    private const string Alpine = "alpine:3.25.0";
    private const string SandboxImage = "apss/sandbox:2.1.340";
    private const string Network = "apss-sandbox";
    private const long Memory = 536870912;

    [Fact]
    public async Task Runs_command_and_streams_stdout_and_stderr_lines()
    {
        DockerTestEnvironment.Require(Alpine);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = new DockerSandboxRuntime(docker);
        var spec = NewSpec(Alpine, ["sh", "-c", "echo one; echo two; echo err >&2"], workspace.Path);
        SandboxHandle? handle = null;
        try
        {
            handle = await runtime.StartAsync(spec, CancellationToken.None);
            var lines = await ReadAll(runtime, handle);
            var exit = await runtime.WaitAsync(handle, CancellationToken.None);

            Assert.Equal(["one", "two"], lines.Where(l => l.Stream == OutputStream.StdOut).Select(l => l.Text));
            Assert.Equal(["err"], lines.Where(l => l.Stream == OutputStream.StdErr).Select(l => l.Text));
            Assert.Equal(0, exit.ExitCode);
        }
        finally
        {
            await Cleanup(runtime, handle);
        }
    }

    [Fact]
    public async Task Runs_with_given_limits_and_never_as_root()
    {
        DockerTestEnvironment.Require(SandboxImage);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = new DockerSandboxRuntime(docker);
        var spec = NewSpec(SandboxImage, ["id", "-u"], workspace.Path) with { MemoryBytes = Memory, Cpus = 1 };
        SandboxHandle? handle = null;
        try
        {
            handle = await runtime.StartAsync(spec, CancellationToken.None);
            var lines = await ReadAll(runtime, handle);
            await runtime.WaitAsync(handle, CancellationToken.None);
            var inspect = await docker.Containers.InspectContainerAsync(handle.ContainerId);

            Assert.Equal([HostIds.Uid.ToString()], lines.Where(l => l.Stream == OutputStream.StdOut).Select(l => l.Text));
            Assert.NotNull(inspect.HostConfig);
            Assert.Equal(Memory, inspect.HostConfig.Memory);
            Assert.Equal(1_000_000_000, inspect.HostConfig.NanoCPUs);
        }
        finally
        {
            await Cleanup(runtime, handle);
        }
    }

    [Fact]
    public async Task Mounts_workspace_writable_and_harness_read_only()
    {
        DockerTestEnvironment.Require(Alpine);
        using var workspace = new TempDir();
        using var harness = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = new DockerSandboxRuntime(docker);
        var spec = NewSpec(Alpine, ["sh", "-c", "echo hi > /workspace/out.txt && touch /harness/x"], workspace.Path)
            with { HarnessHostPath = harness.Path };
        SandboxHandle? handle = null;
        try
        {
            handle = await runtime.StartAsync(spec, CancellationToken.None);
            await ReadAll(runtime, handle);
            var exit = await runtime.WaitAsync(handle, CancellationToken.None);

            Assert.Equal("hi\n", File.ReadAllText(Path.Combine(workspace.Path, "out.txt")));
            Assert.NotEqual(0, exit.ExitCode);
            Assert.False(File.Exists(Path.Combine(harness.Path, "x")));
        }
        finally
        {
            await Cleanup(runtime, handle);
        }
    }

    [Fact]
    public async Task Applies_labels_and_name()
    {
        DockerTestEnvironment.Require(Alpine);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = new DockerSandboxRuntime(docker);
        var spec = NewSpec(Alpine, ["true"], workspace.Path) with
        {
            Labels = new Dictionary<string, string> { ["apss.run-id"] = "r1" }
        };
        SandboxHandle? handle = null;
        try
        {
            handle = await runtime.StartAsync(spec, CancellationToken.None);
            await runtime.WaitAsync(handle, CancellationToken.None);
            var inspect = await docker.Containers.InspectContainerAsync(handle.ContainerId);

            Assert.Equal("/" + spec.Name, inspect.Name);
            Assert.NotNull(inspect.Config);
            Assert.Equal("r1", inspect.Config.Labels["apss.run-id"]);
            Assert.Equal("sandbox", inspect.Config.Labels["apss.role"]);
        }
        finally
        {
            await Cleanup(runtime, handle);
        }
    }

    [Fact]
    public async Task Remove_stops_a_running_container_and_can_repeat()
    {
        DockerTestEnvironment.Require(Alpine);
        using var workspace = new TempDir();
        using var docker = new DockerClientBuilder().Build();
        var runtime = new DockerSandboxRuntime(docker);
        var spec = NewSpec(Alpine, ["sleep", "300"], workspace.Path);
        SandboxHandle? handle = null;
        try
        {
            handle = await runtime.StartAsync(spec, CancellationToken.None);

            await runtime.RemoveAsync(handle, CancellationToken.None);
            await runtime.RemoveAsync(handle, CancellationToken.None);

            await Assert.ThrowsAsync<DockerContainerNotFoundException>(
                () => docker.Containers.InspectContainerAsync(handle.ContainerId));
        }
        finally
        {
            await Cleanup(runtime, handle);
        }
    }

    private static SandboxSpec NewSpec(string image, IReadOnlyList<string> command, string workspace) =>
        new(
            Name: "apss-test-" + Guid.NewGuid().ToString("N"),
            Image: image,
            Command: command,
            WorkspaceHostPath: workspace,
            HarnessHostPath: null,
            Environment: new Dictionary<string, string>(),
            Network: Network,
            MemoryBytes: Memory,
            Cpus: 1,
            Labels: new Dictionary<string, string>());

    private static async Task<List<OutputLine>> ReadAll(ISandboxRuntime runtime, SandboxHandle handle)
    {
        var lines = new List<OutputLine>();
        await foreach (var line in runtime.ReadOutputAsync(handle, CancellationToken.None))
        {
            lines.Add(line);
        }

        return lines;
    }

    private static async Task Cleanup(ISandboxRuntime runtime, SandboxHandle? handle)
    {
        if (handle is not null)
        {
            await runtime.RemoveAsync(handle, CancellationToken.None);
        }
    }
}
