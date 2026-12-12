using Cade.Adapters.ClaudeCode;
using Cade.Worker.Agent;
using Cade.Worker.Git;
using Cade.Worker.Sandbox;

namespace Cade.Tests.Agent;

public sealed class AgentRunnerCleanupTests : IDisposable
{
    private readonly TempDir _output = new();

    public void Dispose() => _output.Dispose();

    [Fact]
    public async Task Run_cancelled_during_create_removes_the_container_by_name_with_a_live_token()
    {
        var runtime = new CancelledCreateRuntime();
        var runner = new AgentRunner(runtime, new ClaudeCodeCli(), Options(), TimeProvider.System);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(Request("r1"), cts.Token));

        Assert.Equal(["cade-run-r1"], runtime.Removed);
        Assert.False(runtime.RemoveTokenWasCancelled);
    }

    [Fact]
    public async Task Failing_removal_without_a_handle_does_not_replace_the_original_exception()
    {
        var runtime = new CancelledCreateRuntime { FailRemoval = true };
        var runner = new AgentRunner(runtime, new ClaudeCodeCli(), Options(), TimeProvider.System);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(Request("r2"), cts.Token));

        Assert.Equal(["cade-run-r2"], runtime.Removed);
    }

    [Fact]
    public async Task Failing_removal_after_a_timeout_during_create_is_not_swallowed()
    {
        var runtime = new CancelledCreateRuntime { FailRemoval = true, WaitForCancellation = true };
        var runner = new AgentRunner(runtime, new ClaudeCodeCli(), Options(TimeSpan.FromMilliseconds(100)), TimeProvider.System);

        await Assert.ThrowsAsync<IOException>(() => runner.RunAsync(Request("r3"), CancellationToken.None));
    }

    private AgentRunRequest Request(string runId) => new(
        runId, "Do the thing.", new Workspace("/nonexistent", "agent/t1", "abc", runId, "t1"), "test-token",
        Path.Combine(_output.Path, "transcript.jsonl"), Path.Combine(_output.Path, "stderr.log"));

    private static AgentRunnerOptions Options(TimeSpan? timeout = null) => new(
        TestImages.FakeClaude, "cade-sandbox", "http://cade-proxy:3128", "/nonexistent", "claude-sonnet-5-5",
        30, 2m, 536870912, 1, timeout ?? TimeSpan.FromSeconds(60));

    private sealed class CancelledCreateRuntime : ISandboxRuntime
    {
        public List<string> Removed { get; } = [];

        public bool RemoveTokenWasCancelled { get; private set; }

        public bool FailRemoval { get; init; }

        public bool WaitForCancellation { get; init; }

        public async Task<SandboxHandle> StartAsync(SandboxSpec spec, CancellationToken ct)
        {
            if (WaitForCancellation)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }

            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("The token should have been cancelled.");
        }

        public IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxHandle handle, CancellationToken ct) =>
            throw new InvalidOperationException("Nothing started.");

        public Task<SandboxExit> WaitAsync(SandboxHandle handle, CancellationToken ct) =>
            throw new InvalidOperationException("Nothing started.");

        public Task RemoveAsync(SandboxHandle handle, CancellationToken ct)
        {
            Removed.Add(handle.ContainerId);
            RemoveTokenWasCancelled = ct.IsCancellationRequested;
            return FailRemoval ? Task.FromException(new IOException("The Docker socket is gone.")) : Task.CompletedTask;
        }
    }
}
