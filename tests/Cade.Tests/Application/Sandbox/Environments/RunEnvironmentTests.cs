using System.Text.RegularExpressions;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Application.Sandbox.Environments;

public sealed partial class RunEnvironmentTests
{
    private static readonly RunId Run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    private readonly CapturingLogger<RunEnvironment> _logger = new();

    [Fact]
    public async Task Open_creates_the_network_of_the_run()
    {
        var runtime = new ScriptedSandboxRuntime("success");

        await using var environment = await new RunEnvironment(runtime, _logger).OpenAsync(
            Run, [], TestContext.Current.CancellationToken);

        Assert.Equal(["create-network cade-run-" + Run.Value], runtime.Events);
        Assert.Equal(RunNetworkName.For(Run), environment.Network);
        Assert.Empty(environment.Variables);
    }

    [Fact]
    public async Task Dispose_removes_the_network_after_a_cancel()
    {
        var runtime = new ScriptedSandboxRuntime("success");
        using var cancellation = new CancellationTokenSource();
        var environment = await new RunEnvironment(runtime, _logger).OpenAsync(Run, [], cancellation.Token);

        await cancellation.CancelAsync();
        await environment.DisposeAsync();

        Assert.Equal(["create-network cade-run-" + Run.Value, "remove-network cade-run-" + Run.Value], runtime.Events);
    }

    [Fact]
    public async Task Failed_removal_is_logged_not_thrown()
    {
        var runtime = new ScriptedSandboxRuntime("success") { NetworkRemovalFailure = "docker is gone" };
        var environment = await new RunEnvironment(runtime, _logger).OpenAsync(Run, [], TestContext.Current.CancellationToken);

        await environment.DisposeAsync();

        var warning = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("cade-run-" + Run.Value, warning.Message, StringComparison.Ordinal);
        Assert.Contains("docker is gone", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sidecar_variable_carries_a_fresh_password()
    {
        var runtime = new ScriptedSandboxRuntime("success");
        var environments = new RunEnvironment(runtime, _logger);

        await using var first = await environments.OpenAsync(Run, [Postgres()], TestContext.Current.CancellationToken);
        await using var second = await environments.OpenAsync(Run, [Postgres()], TestContext.Current.CancellationToken);

        var values = new[] { first.Variables["TEST_DATABASE"], second.Variables["TEST_DATABASE"] };
        Assert.NotEqual(values[0], values[1]);
        Assert.All(values, value => Assert.DoesNotContain("{password}", value, StringComparison.Ordinal));
        Assert.All(values, value => Assert.Matches(ConnectionPattern(), value));
        var specs = runtime.StartedSidecars;
        Assert.Equal(PasswordOf(values[0]), specs[0].Environment["POSTGRES_PASSWORD"]);
        Assert.Equal(PasswordOf(values[1]), specs[1].Environment["POSTGRES_PASSWORD"]);
        Assert.Equal("claushh", specs[0].Environment["POSTGRES_USER"]);
    }

    [Fact]
    public async Task Sidecar_starts_on_the_run_network_under_its_alias()
    {
        var runtime = new ScriptedSandboxRuntime("success");

        await using var environment = await new RunEnvironment(runtime, _logger)
            .OpenAsync(Run, [Postgres()], TestContext.Current.CancellationToken);

        var spec = Assert.Single(runtime.StartedSidecars);
        Assert.Equal("cade-run-" + Run.Value + "-sidecar-postgres", spec.Name.Value);
        Assert.Equal(Run, spec.Run);
        Assert.Equal(RunNetworkName.For(Run), spec.Network);
        Assert.Equal("postgres", spec.Alias);
        Assert.Equal("postgres:17.11", spec.Image.Value);
        Assert.Equal(["pg_isready", "-h", "127.0.0.1"], spec.Ready);
        Assert.Equal(["/var/lib/postgresql/data"], spec.Tmpfs);
        Assert.Equal(new ResourceLimits(536870912, 1), spec.Limits);
    }

    [Fact]
    public async Task Sidecars_stop_before_the_network_is_removed()
    {
        var runtime = new ScriptedSandboxRuntime("success");
        var environment = await new RunEnvironment(runtime, _logger)
            .OpenAsync(Run, [Postgres()], TestContext.Current.CancellationToken);

        await environment.DisposeAsync();

        Assert.Equal(
            [
                "create-network cade-run-" + Run.Value,
                "start-sidecar cade-run-" + Run.Value + "-sidecar-postgres",
                "remove cade-run-" + Run.Value + "-sidecar-postgres",
                "remove-network cade-run-" + Run.Value
            ],
            runtime.Events);
    }

    [Fact]
    public async Task Failed_sidecar_start_removes_what_was_created()
    {
        var runtime = new ScriptedSandboxRuntime("success") { FailingSidecar = "cache" };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new RunEnvironment(runtime, _logger).OpenAsync(
                Run, [Postgres(), Postgres("cache", "CACHE_URL")], TestContext.Current.CancellationToken));

        Assert.Equal("Sidecar cache did not become ready: unhealthy", error.Message);
        Assert.Equal(
            [
                "create-network cade-run-" + Run.Value,
                "start-sidecar cade-run-" + Run.Value + "-sidecar-postgres",
                "remove cade-run-" + Run.Value + "-sidecar-postgres",
                "remove-network cade-run-" + Run.Value
            ],
            runtime.Events);
    }

    [Fact]
    public async Task Sidecar_that_is_not_ready_in_time_fails_and_cleans_up()
    {
        var runtime = new ScriptedSandboxRuntime("success") { HangingSidecar = "postgres" };
        var environments = new RunEnvironment(runtime, _logger) { ReadyTimeout = TimeSpan.FromSeconds(1) };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => environments.OpenAsync(Run, [Postgres()], TestContext.Current.CancellationToken));

        Assert.Equal("Sidecar postgres was not ready within 1 s.", error.Message);
        Assert.Equal("remove-network cade-run-" + Run.Value, runtime.Events[^1]);
    }

    [Fact]
    public async Task Cancelled_open_throws_the_cancellation_and_cleans_up()
    {
        var runtime = new ScriptedSandboxRuntime("success") { HangingSidecar = "postgres" };
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new RunEnvironment(runtime, _logger).OpenAsync(Run, [Postgres()], cancellation.Token));

        Assert.Equal("remove-network cade-run-" + Run.Value, runtime.Events[^1]);
    }

    [Fact]
    public async Task Password_never_reaches_the_log()
    {
        var runtime = new ScriptedSandboxRuntime("success")
        {
            NetworkRemovalFailure = "docker is gone",
            SidecarRemovalFailure = "docker is gone too"
        };
        var environment = await new RunEnvironment(runtime, _logger)
            .OpenAsync(Run, [Postgres()], TestContext.Current.CancellationToken);
        var password = runtime.StartedSidecars[0].Environment["POSTGRES_PASSWORD"];

        await environment.DisposeAsync();

        Assert.NotEmpty(_logger.Entries);
        Assert.Equal(2, _logger.Entries.Count);
        Assert.All(_logger.Entries, entry => Assert.DoesNotContain(password, entry.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Failed_sidecar_removal_does_not_keep_the_network()
    {
        var runtime = new ScriptedSandboxRuntime("success") { SidecarRemovalFailure = "docker is gone" };
        var environment = await new RunEnvironment(runtime, _logger)
            .OpenAsync(Run, [Postgres()], TestContext.Current.CancellationToken);

        await environment.DisposeAsync();

        var warning = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("-sidecar-postgres", warning.Message, StringComparison.Ordinal);
        Assert.Equal("remove-network cade-run-" + Run.Value, runtime.Events[^1]);
    }

    private static SidecarDefinition Postgres(string name = "postgres", string variable = "TEST_DATABASE") =>
        new(
            name,
            ImageReference.Parse("postgres:17.11"),
            new Dictionary<string, string>
            {
                ["POSTGRES_USER"] = "claushh",
                ["POSTGRES_PASSWORD"] = SidecarDefinition.PasswordPlaceholder
            },
            ["pg_isready", "-h", "127.0.0.1"],
            ["/var/lib/postgresql/data"],
            new ResourceLimits(536870912, 1),
            variable,
            "Host=" + name + ";Username=claushh;Password=" + SidecarDefinition.PasswordPlaceholder);

    private static string PasswordOf(string connection) => ConnectionPattern().Match(connection).Groups[1].Value;

    [GeneratedRegex("^Host=postgres;Username=claushh;Password=([0-9a-f]{48})$")]
    private static partial Regex ConnectionPattern();
}
