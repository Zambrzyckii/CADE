using Cade.Adapters.ClaudeCode;
using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Sandbox.Session;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Application.Sandbox.Session;

public sealed class SandboxSessionTests
{
    [Fact]
    public async Task Run_cancelled_during_create_removes_the_container_by_name_with_a_live_token()
    {
        var runtime = new CancelledCreateRuntime();
        var session = new SandboxSession(runtime, TimeProvider.System, NullLogger<SandboxSession>.Instance);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => session.RunAsync(SpecFor("r1"), Ignore, TimeSpan.FromSeconds(60), NoSecrets, cts.Token));

        Assert.Equal([ExpectedName("r1")], runtime.Removed);
        Assert.False(runtime.RemoveTokenWasCancelled);
    }

    [Fact]
    public async Task Failing_removal_without_a_handle_does_not_replace_the_original_exception()
    {
        var runtime = new CancelledCreateRuntime { FailRemoval = true };
        var session = new SandboxSession(runtime, TimeProvider.System, NullLogger<SandboxSession>.Instance);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => session.RunAsync(SpecFor("r2"), Ignore, TimeSpan.FromSeconds(60), NoSecrets, cts.Token));

        Assert.Equal([ExpectedName("r2")], runtime.Removed);
    }

    [Fact]
    public async Task Failing_removal_after_a_timeout_during_create_is_not_swallowed()
    {
        var runtime = new CancelledCreateRuntime { FailRemoval = true, WaitForCancellation = true };
        var session = new SandboxSession(runtime, TimeProvider.System, NullLogger<SandboxSession>.Instance);

        await Assert.ThrowsAsync<IOException>(
            () => session.RunAsync(SpecFor("r3"), Ignore, TimeSpan.FromMilliseconds(100), NoSecrets, CancellationToken.None));
    }

    [Fact]
    public async Task Hanging_sandbox_times_out_and_is_removed()
    {
        var runtime = new ScriptedRuntime { HangAfterLines = true };
        var session = new SandboxSession(runtime, TimeProvider.System, NullLogger<SandboxSession>.Instance);

        var exit = await session.RunAsync(
            SpecFor("r4"), Ignore, TimeSpan.FromMilliseconds(200), NoSecrets, CancellationToken.None);

        Assert.Equal(Termination.TimedOut, exit.Termination);
        Assert.Null(exit.ExitCode);
        Assert.Equal([ExpectedName("r4")], runtime.Removed);
    }

    [Fact]
    public async Task Lines_reach_the_callback_in_order()
    {
        var runtime = new ScriptedRuntime
        {
            Lines = [new(OutputChannel.StdOut, "one"), new(OutputChannel.StdErr, "two"), new(OutputChannel.StdOut, "three")],
            ExitCode = 7
        };
        var session = new SandboxSession(runtime, TimeProvider.System, NullLogger<SandboxSession>.Instance);
        var received = new List<OutputLine>();

        var exit = await session.RunAsync(
            SpecFor("r5"),
            line =>
            {
                received.Add(line);
                return ValueTask.CompletedTask;
            },
            TimeSpan.FromSeconds(60),
            NoSecrets,
            CancellationToken.None);

        Assert.Equal(runtime.Lines, received);
        Assert.Equal(7, exit.ExitCode);
        Assert.Equal(Termination.Exited, exit.Termination);
        Assert.Equal([ExpectedName("r5")], runtime.Removed);
    }

    [Fact]
    public async Task Swallowed_removal_failure_is_logged()
    {
        var runtime = new ReadFailsRuntime { FailRemoval = true };
        var logger = new CapturingLogger<SandboxSession>();
        var session = new SandboxSession(runtime, TimeProvider.System, logger);
        var secrets = new SecretSet([new Secret(ClaudeCodeSecretKeys.OAuthToken, "Docker socket")]);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => session.RunAsync(SpecFor("r6"), Ignore, TimeSpan.FromSeconds(60), secrets, CancellationToken.None));

        var warning = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(ExpectedName("r6"), warning.Message, StringComparison.Ordinal);
        Assert.Contains("The *** is gone.", warning.Message, StringComparison.Ordinal);
    }

    private static SecretSet NoSecrets { get; } = new([]);

    private static ValueTask Ignore(OutputLine line) => ValueTask.CompletedTask;

    private static RunId RunFor(string task) =>
        RunId.For(TaskId.Parse(task), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    private static string ExpectedName(string task) => "cade-run-" + RunFor(task).Value;

    private static SandboxSpec SpecFor(string task) => new(
        SandboxName.For(RunFor(task)),
        RunFor(task),
        ImageReference.Parse(TestImages.FakeClaude),
        new SandboxCommand(["claude"], new Dictionary<string, string>()),
        WorkspaceLocation.Parse("/nonexistent"),
        HarnessLocation.Parse("/nonexistent"),
        new ResourceLimits(536870912, 1),
        RunNetworkName.For(RunFor(task)),
        SandboxRole.Agent);

    private abstract class FakeRuntime : ISandboxRuntime
    {
        public List<string> Removed { get; } = [];

        public bool RemoveTokenWasCancelled { get; private set; }

        public bool FailRemoval { get; init; }

        public string Name => "fake";

        public Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct) =>
            throw new InvalidOperationException("Nothing is resolved.");

        public abstract Task StartAsync(SandboxSpec spec, CancellationToken ct);

        public abstract IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct);

        public abstract Task<long> WaitAsync(SandboxName name, CancellationToken ct);

        public Task<int> RemoveAllAsync(CancellationToken ct) => Task.FromResult(0);

        public Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct) =>
            throw new InvalidOperationException("No sidecar is started.");

        public Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct) =>
            throw new InvalidOperationException("No network is created.");

        public Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct) =>
            throw new InvalidOperationException("No network is removed.");

        public Task<int> RemoveAllNetworksAsync(CancellationToken ct) => Task.FromResult(0);

        public Task RemoveAsync(SandboxName name, CancellationToken ct)
        {
            Removed.Add(name.Value);
            RemoveTokenWasCancelled = ct.IsCancellationRequested;
            return FailRemoval ? Task.FromException(new IOException("The Docker socket is gone.")) : Task.CompletedTask;
        }
    }

    private sealed class CancelledCreateRuntime : FakeRuntime
    {
        public bool WaitForCancellation { get; init; }

        public override async Task StartAsync(SandboxSpec spec, CancellationToken ct)
        {
            if (WaitForCancellation)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }

            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("The token should have been cancelled.");
        }

        public override IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct) =>
            throw new InvalidOperationException("Nothing started.");

        public override Task<long> WaitAsync(SandboxName name, CancellationToken ct) =>
            throw new InvalidOperationException("Nothing started.");
    }

    private sealed class ReadFailsRuntime : FakeRuntime
    {
        public override Task StartAsync(SandboxSpec spec, CancellationToken ct) => Task.CompletedTask;

        public override IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct) =>
            throw new InvalidOperationException("The log stream broke.");

        public override Task<long> WaitAsync(SandboxName name, CancellationToken ct) =>
            throw new InvalidOperationException("Nothing was read.");
    }

    private sealed class ScriptedRuntime : FakeRuntime
    {
        public IReadOnlyList<OutputLine> Lines { get; init; } = [];

        public long ExitCode { get; init; }

        public bool HangAfterLines { get; init; }

        public override Task StartAsync(SandboxSpec spec, CancellationToken ct) => Task.CompletedTask;

        public override async IAsyncEnumerable<OutputLine> ReadOutputAsync(
            SandboxName name, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var line in Lines)
            {
                yield return line;
            }

            if (HangAfterLines)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
        }

        public override Task<long> WaitAsync(SandboxName name, CancellationToken ct) => Task.FromResult(ExitCode);
    }
}
