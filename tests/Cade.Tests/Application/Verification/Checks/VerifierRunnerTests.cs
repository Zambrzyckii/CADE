using System.Runtime.Versioning;
using System.Text;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Verification;
using Cade.Application.Verification.Checks;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Application.Verification.Checks;

[SupportedOSPlatform("linux")]
public sealed class VerifierRunnerTests
{
    private const string VerifierRun = "t1-20261210080910-verify-1";

    [Fact]
    public async Task Every_check_runs_in_its_own_container_on_the_run_network()
    {
        await using var scenario = RunScenario.InProcess();

        var (run, runtime, head) = await RunAsync(scenario);

        Assert.Equal(VerifierRun, run.Run.Value);
        Assert.Equal(
            [$"cade-run-{VerifierRun}-check-a", $"cade-run-{VerifierRun}-check-b", $"cade-run-{VerifierRun}-check-arch"],
            runtime.VerifierSpecs.Select(spec => spec.Name.Value));
        Assert.All(runtime.VerifierSpecs, spec =>
        {
            Assert.Equal(run.Run, spec.Run);
            Assert.Equal(RunNetworkName.For(run.Run), spec.Network);
            Assert.Equal(SandboxRole.Verifier, spec.Role);
            Assert.Null(spec.Handoff);
            Assert.Equal(Path.Combine(Path.GetDirectoryName(head.Location.Value)!, VerifierRun), spec.Workspace?.Value);
            Assert.Equal(SandboxLayout.CheckCommand, spec.Command.Arguments[0]);
        });
        Assert.Equal(["a", "b", "arch"], runtime.VerifierSpecs.Select(spec => spec.Command.Arguments[1]));
        Assert.All(runtime.VerifierSpecs, spec => Assert.Equal(2, spec.Command.Arguments.Count));
    }

    [Fact]
    public async Task Check_containers_get_no_secret()
    {
        await using var scenario = RunScenario.InProcess();

        var (_, runtime, _) = await RunAsync(scenario);

        Assert.All(runtime.VerifierSpecs, spec =>
        {
            Assert.Equal(
                [SandboxLayout.ProjectVariable, "TEST_DATABASE"], spec.Command.Environment.Keys.Order(StringComparer.Ordinal));
            Assert.Equal("sample", spec.Command.Environment[SandboxLayout.ProjectVariable]);
            Assert.DoesNotContain(
                spec.Command.Environment.Values, value => value.Contains(RunScenario.ClaudeToken, StringComparison.Ordinal));
        });
    }

    [Fact]
    public async Task Sidecar_variable_named_like_the_project_variable_is_refused()
    {
        var runtime = new ScriptedSandboxRuntime("success");
        await using var scenario = RunScenario.InProcess().WithRuntime(runtime);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunAsync(scenario, Postgres() with { ConnectionVariable = SandboxLayout.ProjectVariable }));

        Assert.Contains(SandboxLayout.ProjectVariable, exception.Message);
        Assert.Empty(runtime.VerifierSpecs);
        Assert.Equal(WorkspaceState.Deleted, scenario.WorkspaceStateOf(VerifierRun));
    }

    [Fact]
    public async Task Results_keep_status_exit_and_output()
    {
        await using var scenario = RunScenario.InProcess();
        scenario.Sandbox!.Check("b", new ScriptedCheck(1, "FAIL b (exit 1, 0 s)", "boom"));

        var (run, _, _) = await RunAsync(scenario);

        Assert.Equal(
            [
                new CheckResult("a", CheckRung.Checks, CheckStatus.Passed, 0, "ok a (0 s)"),
                new CheckResult("b", CheckRung.Checks, CheckStatus.Failed, 1, "FAIL b (exit 1, 0 s)\nboom"),
                new CheckResult("arch", CheckRung.Architecture, CheckStatus.Passed, 0, "ok arch (0 s)")
            ],
            run.Checks);
    }

    [Fact]
    public async Task Output_of_a_result_keeps_the_last_64_KiB_in_whole_lines()
    {
        await using var scenario = RunScenario.InProcess();
        var lines = Enumerable.Range(1, 100).Select(number => $"{number:D3} " + new string('x', 995)).ToArray();
        scenario.Sandbox!.Check("a", new ScriptedCheck(1, lines));

        var (run, _, _) = await RunAsync(scenario);

        var output = run.Checks[0].Output;
        var kept = output.Split('\n');
        Assert.True(Encoding.UTF8.GetByteCount(output) <= VerifierRunner.MaxOutputBytes);
        Assert.Equal(lines[^1], kept[^1]);
        Assert.Equal(lines[^kept.Length..], kept);
        Assert.True(kept.Length > 60);
    }

    [Fact]
    public async Task Checkout_and_network_are_removed_after_a_failed_start()
    {
        var runtime = new ScriptedSandboxRuntime("success") { FailingCheck = "b" };
        await using var scenario = RunScenario.InProcess().WithRuntime(runtime);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(scenario));

        Assert.Equal(WorkspaceState.Deleted, scenario.WorkspaceStateOf(VerifierRun));
        Assert.Equal($"remove-network cade-run-{VerifierRun}", runtime.Events[^1]);
        Assert.Contains($"remove cade-run-{VerifierRun}-sidecar-postgres", runtime.Events);
        Assert.Equal(2, runtime.VerifierSpecs.Count);
    }

    [Fact]
    public async Task Output_goes_to_the_run_directory()
    {
        await using var scenario = RunScenario.InProcess();
        scenario.Sandbox!.Check("b", new ScriptedCheck(1, "FAIL b (exit 1, 0 s)", "boom"));

        await RunAsync(scenario);

        Assert.Equal(
            ["ok a (0 s)", "FAIL b (exit 1, 0 s)", "boom", "ok arch (0 s)"],
            File.ReadAllLines(Path.Combine(scenario.RunDirectoryOf(VerifierRun), "transcript.jsonl")));
    }

    private static async Task<(VerifierRun Run, ScriptedSandboxRuntime Runtime, Workspace Head)> RunAsync(
        RunScenario scenario, SidecarDefinition? sidecar = null)
    {
        var services = scenario.Services;
        var (head, commit) = await CommittedWorkspace.CreateAsync(
            services, "committed.txt", "committed\n", TestContext.Current.CancellationToken);
        var project = SampleRun.Verification() with
        {
            Project = "sample",
            Checks = [new CheckCommand("a", "true", 60), new CheckCommand("b", "true", 60)],
            Architecture = [new CheckCommand("arch", "true", 60)]
        };

        var run = await services.GetRequiredService<VerifierRunner>().RunAsync(
            new VerifierRunRequest(SampleRun.Task(), head, commit, project, [sidecar ?? Postgres()], 1),
            TestContext.Current.CancellationToken);

        return (run, scenario.Sandbox!, head);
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
            "Host=postgres;Password=" + SidecarDefinition.PasswordPlaceholder);
}
