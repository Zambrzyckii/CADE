using System.Text.Json;
using System.Text.RegularExpressions;
using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Sandbox.Session;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Docker.DotNet;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Shared;

[Trait("Category", "Docker")]
public sealed class CadeCheckTests : IAsyncLifetime
{
    private const string Project = "fixture";

    private readonly DockerClient _docker = new DockerClientBuilder().Build();
    private readonly TempDir _harness = new();
    private readonly TempDir _workspace = new();
    private TestRunNetwork _network = null!;
    private ISandboxRuntime _runtime = null!;

    public async ValueTask InitializeAsync()
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude);
        _runtime = TestRunNetwork.NewRuntime(_docker, DockerTestEnvironment.ProxyContainer);
        _network = await TestRunNetwork.CreateAsync(_docker, TestContext.Current.CancellationToken);
        var bin = Directory.CreateDirectory(Path.Combine(_harness.Path, "bin")).FullName;
        var script = Path.Combine(bin, "cade-check");
        File.Copy(Path.Combine(RepositoryRoot.Path, "harness", "bin", "cade-check"), script);
    }

    public async ValueTask DisposeAsync()
    {
        if (_network is not null)
        {
            await _network.DisposeAsync();
        }

        _docker.Dispose();
        _workspace.Dispose();
        _harness.Dispose();
    }

    [Fact]
    public async Task Passing_check_prints_one_line()
    {
        WriteVerifiers(Check("pass", "true"));

        var result = await RunAsync();

        Assert.Equal(0, result.Exit.ExitCode);
        var line = Assert.Single(result.StdOut);
        Assert.Matches(@"^ok pass \(\d+ s\)$", line);
        Assert.Empty(result.StdErr);
    }

    [Fact]
    public async Task Failing_check_prints_its_error_lines()
    {
        WriteVerifiers(Check("fail", "echo building; echo 'error CS1002: ; expected'; exit 3"));

        var result = await RunAsync();

        Assert.Equal(1, result.Exit.ExitCode);
        Assert.Equal(3, result.StdOut.Count);
        Assert.Matches(@"^FAIL fail \(exit 3, \d+ s\)$", result.StdOut[0]);
        Assert.Equal("error CS1002: ; expected", result.StdOut[1]);
        Assert.Equal("full output: /tmp/cade-check/fail.log", result.StdOut[2]);
        Assert.DoesNotContain("building", result.StdOut);
    }

    [Fact]
    public async Task Failure_without_error_lines_shows_the_last_30()
    {
        WriteVerifiers(Check("many", "seq 1 40; exit 1"));

        var result = await RunAsync();

        Assert.Equal(1, result.Exit.ExitCode);
        Assert.Matches(@"^FAIL many \(exit 1, \d+ s\)$", result.StdOut[0]);
        Assert.Equal(
            Enumerable.Range(11, 30).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            result.StdOut[1..^1]);
        Assert.Equal("full output: /tmp/cade-check/many.log", result.StdOut[^1]);
    }

    [Fact]
    public async Task Excerpt_drops_repeats_and_cuts_long_lines()
    {
        WriteVerifiers(Check("noisy", "for i in 1 2 3; do echo 'error: same'; done; printf 'error: %0400d\\n' 0; exit 1"));

        var result = await RunAsync();

        Assert.Equal(4, result.StdOut.Count);
        Assert.Equal("error: same", result.StdOut[1]);
        Assert.Equal(300, result.StdOut[2].Length);
        Assert.StartsWith("error: 000", result.StdOut[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Timed_out_check_is_killed_with_its_children()
    {
        WriteVerifiers(Check("slow", "sleep 30 & sleep 30", timeoutSeconds: 1));

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var result = await RunWithAsync(Project, TimeSpan.FromSeconds(15));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(6), $"The container ran for {stopwatch.Elapsed}.");
        Assert.Equal(Termination.Exited, result.Exit.Termination);
        Assert.Equal(1, result.Exit.ExitCode);
        Assert.Equal("FAIL slow (timed out after 1 s)", result.StdOut[0]);
        Assert.Equal("full output: /tmp/cade-check/slow.log", result.StdOut[^1]);
    }

    [Fact]
    public async Task Check_ends_when_the_shell_exits_while_a_child_holds_the_output()
    {
        WriteVerifiers(Check("lingering", "sleep 30 & true"));

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var result = await RunWithAsync(Project, TimeSpan.FromSeconds(25));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"The container ran for {stopwatch.Elapsed}.");
        Assert.Equal(Termination.Exited, result.Exit.Termination);
        Assert.Equal(0, result.Exit.ExitCode);
        var line = Assert.Single(result.StdOut);
        Assert.Matches(@"^ok lingering \([0-5] s\)$", line);
    }

    [Fact]
    public async Task Termination_signal_kills_the_running_check()
    {
        WriteVerifiers(Check("slow", "sleep 31 & sleep 32"));

        var result = await RunCommandAsync(
            ["bash", "-c", $"{SandboxLayout.CheckCommand} & pid=$!; sleep 2; kill -TERM $pid; wait $pid; echo \"code=$?\"; ps -eo args | grep -c '[s]leep 3'"],
            Project,
            null);

        Assert.Equal(["code=143", "0"], result.StdOut);
    }

    [Fact]
    public async Task Every_check_runs_and_a_summary_follows()
    {
        WriteVerifiers(
            [Check("pass", "true"), Check("fail", "exit 1")],
            [Check("arch", "true")]);

        var result = await RunAsync();

        Assert.Equal(1, result.Exit.ExitCode);
        Assert.Equal(5, result.StdOut.Count);
        Assert.Matches(@"^ok pass \(\d+ s\)$", result.StdOut[0]);
        Assert.Matches(@"^FAIL fail \(exit 1, \d+ s\)$", result.StdOut[1]);
        Assert.Equal("full output: /tmp/cade-check/fail.log", result.StdOut[2]);
        Assert.Matches(@"^ok arch \(\d+ s\)$", result.StdOut[3]);
        Assert.Equal("cade-check: 2 passed, 1 failed", result.StdOut[4]);
    }

    [Fact]
    public async Task Named_check_runs_alone()
    {
        WriteVerifiers(
            [Check("pass", "true"), Check("fail", "exit 1")],
            [Check("arch", "true")]);

        var result = await RunAsync("pass");

        Assert.Equal(0, result.Exit.ExitCode);
        var line = Assert.Single(result.StdOut);
        Assert.Matches(@"^ok pass \(\d+ s\)$", line);
    }

    [Fact]
    public async Task Unknown_check_name_lists_the_known_ones()
    {
        WriteVerifiers(
            [Check("pass", "true"), Check("fail", "exit 1")],
            [Check("arch", "true")]);

        var result = await RunAsync("ghost");

        Assert.Equal(2, result.Exit.ExitCode);
        Assert.Empty(result.StdOut);
        Assert.Equal(["cade-check: no check named 'ghost'. Known checks: pass, fail, arch."], result.StdErr);
    }

    [Fact]
    public async Task Missing_project_is_a_usage_error()
    {
        WriteVerifiers(Check("pass", "true"));

        var result = await RunWithAsync(null);

        Assert.Equal(2, result.Exit.ExitCode);
        Assert.Empty(result.StdOut);
        var line = Assert.Single(result.StdErr);
        Assert.StartsWith("cade-check: ", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_json_is_a_usage_error()
    {
        File.WriteAllText(VerifiersPath(), "{ not json");

        var result = await RunAsync();

        Assert.Equal(2, result.Exit.ExitCode);
        Assert.Empty(result.StdOut);
        var line = Assert.Single(result.StdErr);
        Assert.StartsWith("cade-check: ", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_check_list_has_its_own_message()
    {
        WriteVerifiers([]);

        var all = await RunAsync();
        var named = await RunAsync("pass");

        Assert.Equal(2, all.Exit.ExitCode);
        Assert.Empty(all.StdOut);
        Assert.Equal(["cade-check: verifiers.json holds no checks"], all.StdErr);
        Assert.Equal(2, named.Exit.ExitCode);
        Assert.Empty(named.StdOut);
        Assert.Equal(["cade-check: verifiers.json holds no checks"], named.StdErr);
    }

    [Fact]
    public async Task Invalid_check_name_is_refused()
    {
        WriteVerifiers(Check("pass", "true"), Check("Bad Name", "true"));

        var result = await RunAsync();

        Assert.Equal(2, result.Exit.ExitCode);
        Assert.Empty(result.StdOut);
        Assert.Equal(["cade-check: invalid check name 'Bad Name'"], result.StdErr);
    }

    [Fact]
    public async Task More_than_one_argument_prints_the_usage()
    {
        WriteVerifiers(Check("pass", "true"));

        var result = await RunAsync("pass", "pass");

        Assert.Equal(2, result.Exit.ExitCode);
        Assert.Equal(["usage: cade-check [check name]"], result.StdErr);
    }

    private static object Check(string name, string run, int timeoutSeconds = 60) =>
        new { name, run, timeoutSeconds };

    private string VerifiersPath()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_harness.Path, "projects", Project)).FullName;
        return Path.Combine(directory, "verifiers.json");
    }

    private void WriteVerifiers(params object[] verifiers) => WriteVerifiers(verifiers, null);

    private void WriteVerifiers(object[] verifiers, object[]? architecture)
    {
        var document = architecture is null ? (object)new { verifiers } : new { verifiers, architecture };
        File.WriteAllText(VerifiersPath(), JsonSerializer.Serialize(document));
    }

    private async Task<CheckRun> RunAsync(params string[] arguments) => await RunWithAsync(Project, null, arguments);

    private async Task<CheckRun> RunWithAsync(string? project, TimeSpan? timeout = null, params string[] arguments) =>
        await RunCommandAsync([SandboxLayout.CheckCommand, .. arguments], project, timeout);

    private async Task<CheckRun> RunCommandAsync(IReadOnlyList<string> command, string? project, TimeSpan? timeout)
    {
        var run = RunId.For(
            TaskId.Parse("c" + Guid.NewGuid().ToString("N")), new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
        var environment = new Dictionary<string, string>();
        if (project is not null)
        {
            environment[SandboxLayout.ProjectVariable] = project;
        }

        var spec = new SandboxSpec(
            SandboxName.For(run),
            run,
            ImageReference.Parse(TestImages.FakeClaude),
            new SandboxCommand(command, environment),
            WorkspaceLocation.Parse(_workspace.Path),
            HarnessLocation.Parse(_harness.Path),
            new ResourceLimits(536870912, 1),
            _network.Network,
            SandboxRole.Verifier);
        var stdOut = new List<string>();
        var stdErr = new List<string>();
        var session = new SandboxSession(_runtime, TimeProvider.System, NullLogger<SandboxSession>.Instance);

        var exit = await session.RunAsync(
            spec,
            line =>
            {
                (line.Channel == OutputChannel.StdOut ? stdOut : stdErr).Add(line.Text);
                return ValueTask.CompletedTask;
            },
            timeout ?? TimeSpan.FromSeconds(60),
            new SecretSet([]),
            TestContext.Current.CancellationToken);
        return new CheckRun(exit, stdOut, stdErr);
    }

    private sealed record CheckRun(SandboxExit Exit, List<string> StdOut, List<string> StdErr);
}
