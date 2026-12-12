using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Worker.Agent;
using Cade.Worker.Git;
using Docker.DotNet;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Agent;

[Trait("Category", "Docker")]
public sealed class AgentRunnerTests : IDisposable
{
    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _mirrors = new();
    private readonly TempDir _workspaces = new();
    private readonly TempDir _harness = new();
    private readonly TempDir _output = new();
    private readonly RunId _run = RunId.For(
        TaskId.Parse("r" + Guid.NewGuid().ToString("N")), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));
    private readonly Workspace _workspace;

    public AgentRunnerTests()
    {
        var mirrorPath = new RepoMirror(_mirrors.Path).EnsureUpToDate(_source.Path, "acme/widgets");
        _workspace = Workspaces.Create(mirrorPath, _workspaces.Path, "t1", "main", _run.Value);
    }

    public void Dispose()
    {
        _output.Dispose();
        _harness.Dispose();
        _workspaces.Dispose();
        _mirrors.Dispose();
        _source.Dispose();
    }

    private string TranscriptPath => Path.Combine(_output.Path, "transcript.jsonl");

    private string StderrPath => Path.Combine(_output.Path, "stderr.log");

    private string FakeFile(string name) => Path.Combine(_workspace.Path, ".git", "cade-fake", name);

    [Fact]
    public async Task Successful_run_returns_session_result_and_tool_count()
    {
        var result = await Run("success");

        Assert.Equal("s-fake", result.Session?.SessionId);
        Assert.Equal("success", result.Finished?.Subtype);
        Assert.Equal(1, result.ToolCalls);
        Assert.Equal(0, result.ExitCode);
        Assert.False(result.TimedOut);
        Assert.True(File.Exists(Path.Combine(_workspace.Path, "fake-change.txt")));
    }

    [Fact]
    public async Task Transcript_keeps_every_stdout_line()
    {
        await Run("success");

        var lines = File.ReadAllLines(TranscriptPath);
        Assert.Equal(5, lines.Length);
        Assert.Equal("plain text noise that is not JSON", lines[2]);
    }

    [Fact]
    public async Task Passes_exact_flags_and_environment_names()
    {
        await Run("success");

        Assert.Equal(
            [
                "-p", "Do the thing.", "--output-format", "stream-json", "--verbose", "--model", "claude-sonnet-5-5",
                "--max-turns", "30", "--max-budget-usd", "2", "--permission-mode", "bypassPermissions"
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

        var result = await Run("hang", TimeSpan.FromSeconds(5));

        Assert.True(result.TimedOut);
        Assert.Null(result.ExitCode);
        Assert.NotNull(result.Session);
        await Assert.ThrowsAsync<DockerContainerNotFoundException>(
            () => docker.Containers.InspectContainerAsync("cade-run-" + _run.Value));
    }

    [Fact]
    public async Task Cancelled_run_removes_the_container_and_throws()
    {
        using var docker = new DockerClientBuilder().Build();
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromSeconds(3));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run("hang", ct: cts.Token));

        await Assert.ThrowsAsync<DockerContainerNotFoundException>(
            () => docker.Containers.InspectContainerAsync("cade-run-" + _run.Value));
    }

    [Fact]
    public async Task Failing_agent_reports_exit_code_and_error_result()
    {
        var result = await Run("fail");

        Assert.Equal(1, result.ExitCode);
        Assert.True(result.Finished?.IsError);
        Assert.Equal("error_during_execution", result.Finished?.Subtype);
    }

    private async Task<AgentRunResult> Run(string scenario, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude);
        using var docker = new DockerClientBuilder().Build();
        var options = new AgentRunnerOptions(
            Image: TestImages.FakeClaude,
            HarnessHostPath: _harness.Path,
            Model: "claude-sonnet-5-5",
            MaxTurns: 30,
            MaxBudgetUsd: 2m,
            MemoryBytes: 536870912,
            Cpus: 1,
            Timeout: timeout ?? TimeSpan.FromSeconds(60));
        var runner = new AgentRunner(
            new DockerSandboxRuntime(
                docker,
                Options.Create(new DockerSandboxOptions { Network = DockerTestEnvironment.SandboxNetwork, ProxyUrl = "http://cade-proxy:3128" })),
            new ClaudeCodeCli(),
            options,
            TimeProvider.System);
        Directory.CreateDirectory(Path.GetDirectoryName(FakeFile("script"))!);
        File.WriteAllText(FakeFile("script"), scenario);

        return await runner.RunAsync(
            new AgentRunRequest(_run, "Do the thing.", _workspace, "test-token", TranscriptPath, StderrPath),
            ct);
    }
}
