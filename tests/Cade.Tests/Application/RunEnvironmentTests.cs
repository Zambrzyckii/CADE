using Cade.Application.Sandbox;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Application;

public sealed class RunEnvironmentTests
{
    private static readonly RunId Run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    private readonly CapturingLogger<RunEnvironment> _logger = new();

    [Fact]
    public async Task Open_creates_the_network_of_the_run()
    {
        var runtime = new ScriptedSandboxRuntime("success");

        await using var environment = await new RunEnvironment(runtime, _logger).OpenAsync(Run, TestContext.Current.CancellationToken);

        Assert.Equal(["create-network cade-run-" + Run.Value], runtime.Events);
        Assert.Equal(RunNetworkName.For(Run), environment.Network);
        Assert.Empty(environment.Variables);
    }

    [Fact]
    public async Task Dispose_removes_the_network_after_a_cancel()
    {
        var runtime = new ScriptedSandboxRuntime("success");
        using var cancellation = new CancellationTokenSource();
        var environment = await new RunEnvironment(runtime, _logger).OpenAsync(Run, cancellation.Token);

        await cancellation.CancelAsync();
        await environment.DisposeAsync();

        Assert.Equal(["create-network cade-run-" + Run.Value, "remove-network cade-run-" + Run.Value], runtime.Events);
    }

    [Fact]
    public async Task Failed_removal_is_logged_not_thrown()
    {
        var runtime = new ScriptedSandboxRuntime("success") { NetworkRemovalFailure = "docker is gone" };
        var environment = await new RunEnvironment(runtime, _logger).OpenAsync(Run, TestContext.Current.CancellationToken);

        await environment.DisposeAsync();

        var warning = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("cade-run-" + Run.Value, warning.Message, StringComparison.Ordinal);
        Assert.Contains("docker is gone", warning.Message, StringComparison.Ordinal);
    }
}
