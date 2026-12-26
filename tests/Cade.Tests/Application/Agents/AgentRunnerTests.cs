using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Local.Runs;
using Cade.Application.Agents;
using Cade.Application.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Sandbox.Session;
using Cade.Application.Verification;
using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Docker.DotNet;
using NetworksListParameters = Docker.DotNet.Models.NetworksListParameters;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application.Agents;

[Trait("Category", "Docker")]
public sealed class AgentRunnerTests : IDisposable
{
    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly TempDir _harness = new();
    private readonly TempDir _runs = new();
    private readonly RunId _run = RunId.For(
        TaskId.Parse("r" + Guid.NewGuid().ToString("N")), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));
    private readonly Workspace _workspace;

    public AgentRunnerTests()
    {
        _workspace = TestStorage.CreateWorkspace(_data.Path, _source.Path, _run);
    }

    public void Dispose()
    {
        _runs.Dispose();
        _harness.Dispose();
        _data.Dispose();
        _source.Dispose();
    }

    private string TranscriptPath => Path.Combine(_runs.Path, _run.Value, RunDirectoryLayout.TranscriptFile);

    private string FakeFile(string name) => Path.Combine(_workspace.Location.Value, ".git", "cade-fake", name);

    [Fact]
    public async Task Successful_run_returns_session_result_and_tool_count()
    {
        var result = await Run("success", ct: TestContext.Current.CancellationToken);

        Assert.Equal("s-fake", result.Session?.SessionId);
        Assert.Equal("success", result.Finished?.Subtype);
        Assert.Equal(1, result.ToolCalls);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(Termination.Exited, result.Termination);
        Assert.True(File.Exists(Path.Combine(_workspace.Location.Value, "fake-change.txt")));
    }

    [Fact]
    public async Task Transcript_keeps_every_stdout_line()
    {
        await Run("success", ct: TestContext.Current.CancellationToken);

        var lines = File.ReadAllLines(TranscriptPath);
        Assert.Equal(5, lines.Length);
        Assert.Equal("plain text noise that is not JSON", lines[2]);
    }

    [Fact]
    public async Task Passes_exact_flags_and_environment_names()
    {
        await Run("success", ct: TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                "-p", "Do the thing.", "--output-format", "stream-json", "--verbose", "--model", "claude-sonnet-5-5",
                "--effort", "high", "--max-turns", "30", "--max-budget-usd", "2", "--permission-mode", "bypassPermissions"
            ],
            File.ReadAllLines(FakeFile("argv")));
        Assert.Superset(
            new HashSet<string>
            {
                "CLAUDE_CODE_OAUTH_TOKEN", "HTTPS_PROXY", "HTTP_PROXY", "https_proxy", "http_proxy", "NO_PROXY", "no_proxy",
                "DISABLE_UPDATES", "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"
            },
            File.ReadAllLines(FakeFile("env")).ToHashSet());
    }

    [Fact]
    public async Task Hanging_agent_is_stopped_at_timeout_and_removed()
    {
        using var docker = new DockerClientBuilder().Build();

        var result = await Run("hang", TimeSpan.FromSeconds(5), ct: TestContext.Current.CancellationToken);

        Assert.Equal(Termination.TimedOut, result.Termination);
        Assert.Null(result.ExitCode);
        Assert.NotNull(result.Session);
        await Assert.ThrowsAsync<DockerContainerNotFoundException>(
            () => docker.Containers.InspectContainerAsync("cade-run-" + _run.Value, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Cancelled_run_removes_the_container_and_throws()
    {
        using var docker = new DockerClientBuilder().Build();
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromSeconds(3));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run("hang", ct: cts.Token));

        await Assert.ThrowsAsync<DockerContainerNotFoundException>(
            () => docker.Containers.InspectContainerAsync("cade-run-" + _run.Value, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Failing_agent_reports_exit_code_and_error_result()
    {
        var result = await Run("fail", ct: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.ExitCode);
        Assert.True(result.Finished?.IsError);
        Assert.Equal("error_during_execution", result.Finished?.Subtype);
    }

    [Fact]
    public async Task Sandbox_sees_the_sidecar_variable_and_the_project()
    {
        DockerTestEnvironment.Require(TestImages.Postgres);
        using var docker = new DockerClientBuilder().Build();

        await Run("success", sidecars: [Postgres()], ct: TestContext.Current.CancellationToken);

        var names = File.ReadAllLines(FakeFile("env")).ToHashSet();
        Assert.Contains("TEST_DATABASE", names);
        Assert.Contains("CADE_PROJECT", names);
        await Assert.ThrowsAsync<DockerContainerNotFoundException>(
            () => docker.Containers.InspectContainerAsync(
                "cade-run-" + _run.Value + "-sidecar-postgres", TestContext.Current.CancellationToken));
        Assert.Empty(await docker.Networks.ListNetworksAsync(
            new NetworksListParameters
            {
                Filters = new Dictionary<string, IDictionary<string, bool>>
                {
                    ["name"] = new Dictionary<string, bool> { [RunNetworkName.For(_run).Value] = true }
                }
            },
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Run_from_context_returns_timed_out()
    {
        var run = NewRun(RunKind.Implement);
        run.AttachWorkspace(_workspace);
        Directory.CreateDirectory(Path.GetDirectoryName(FakeFile("script"))!);
        File.WriteAllText(FakeFile("script"), "hang");

        var outcome = await RunFromContext(
            run, SampleRun.Profile() with { Timeout = TimeSpan.FromSeconds(5) }, [], TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.TimedOut, outcome);
        Assert.Equal(Termination.TimedOut, run.Telemetry?.Termination);
    }

    [Fact]
    public async Task Review_run_starts_no_sidecars()
    {
        var run = NewRun(RunKind.Review);

        var outcome = await RunFromContext(
            run, SampleRun.Profile() with { Answer = AnswerKind.Verdict }, [AbsentSidecar()],
            TestContext.Current.CancellationToken);

        Assert.Null(outcome);
    }

    private static SidecarDefinition Postgres() =>
        new(
            "postgres",
            ImageReference.Parse(TestImages.Postgres),
            new Dictionary<string, string> { ["POSTGRES_PASSWORD"] = SidecarDefinition.PasswordPlaceholder },
            ["pg_isready", "-h", "127.0.0.1"],
            ["/var/lib/postgresql/data"],
            new ResourceLimits(536870912, 1),
            "TEST_DATABASE",
            "Host=postgres;Username=postgres;Password=" + SidecarDefinition.PasswordPlaceholder);

    private async Task<AgentTelemetry> Run(
        string scenario, TimeSpan? timeout = null, IReadOnlyList<SidecarDefinition>? sidecars = null,
        CancellationToken ct = default)
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude);
        using var docker = new DockerClientBuilder().Build();
        var runtime = TestRunNetwork.NewRuntime(docker, DockerTestEnvironment.ProxyContainer);
        var runner = new AgentRunner(
            new ClaudeCodeCli(),
            new FileRunOutputStore(new RunDirectoryLayout(_runs.Path), TestStorage.Under(_runs.Path)),
            new SandboxSession(runtime, TimeProvider.System, NullLogger<SandboxSession>.Instance),
            new RunEnvironment(runtime, NullLogger<RunEnvironment>.Instance),
            Options.Create(new SandboxOptions { Image = TestImages.FakeClaude, MemoryBytes = 536870912, Cpus = 1 }));
        Directory.CreateDirectory(Path.GetDirectoryName(FakeFile("script"))!);
        File.WriteAllText(FakeFile("script"), scenario);

        return await runner.RunAsync(
            new AgentRunRequest(
                Run: _run,
                Kind: RunKind.Implement,
                Prompt: "Do the thing.",
                Workspace: _workspace.Location,
                Harness: HarnessLocation.Parse(_harness.Path),
                Secrets: new SecretSet([new Secret(ClaudeCodeSecretKeys.OAuthToken, "test-token")]),
                Image: ImageReference.Parse(TestImages.FakeClaude),
                Profile: new AgentProfile("claude-sonnet-5-5", "high", 30, 2m, timeout ?? TimeSpan.FromSeconds(60), null),
                Project: ProjectName.Parse("sample"),
                Sidecars: sidecars ?? [],
                Handoff: null,
                Events: SampleRun.Events()),
            ct);
    }

    private static Run NewRun(RunKind kind) =>
        Cade.Domain.Runs.Run.Start(
            kind,
            SampleRun.Task() with { Id = TaskId.Parse("r" + Guid.NewGuid().ToString("N")) },
            RepositoryId.Parse("acme/widgets"),
            BranchName.Parse("main"),
            new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    private async Task<RunOutcome?> RunFromContext(
        Run run, AgentProfile profile, IReadOnlyList<SidecarDefinition> sidecars, CancellationToken ct)
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude);
        using var docker = new DockerClientBuilder().Build();
        var runtime = TestRunNetwork.NewRuntime(docker, DockerTestEnvironment.ProxyContainer);
        var runner = new AgentRunner(
            new ClaudeCodeCli(),
            new FileRunOutputStore(new RunDirectoryLayout(_runs.Path), TestStorage.Under(_runs.Path)),
            new SandboxSession(runtime, TimeProvider.System, NullLogger<SandboxSession>.Instance),
            new RunEnvironment(runtime, NullLogger<RunEnvironment>.Instance),
            Options.Create(new SandboxOptions { Image = TestImages.FakeClaude, MemoryBytes = 536870912, Cpus = 1 }));
        var prepared = SampleRun.Prepared(TestImages.FakeClaude) with
        {
            Harness = HarnessLocation.Parse(_harness.Path),
            Secrets = new SecretSet([new Secret(ClaudeCodeSecretKeys.OAuthToken, "test-token")]),
            Sidecars = sidecars,
        };

        var context = new RunContext(
            Run: run,
            Prepared: prepared,
            Request: SampleRun.Request(run.Kind),
            Profile: profile,
            Shape: StubRunKind.ShapeOf(run.Kind),
            Events: SampleRun.Events());
        return await runner.RunAsync(context, handoff: null, ct);
    }

    private static SidecarDefinition AbsentSidecar() =>
        Postgres() with { Image = ImageReference.Parse("cade/no-such-sidecar:test") };
}
