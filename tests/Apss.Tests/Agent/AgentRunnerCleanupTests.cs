using Apss.Worker.Agent;
using Apss.Worker.Git;
using Apss.Worker.Sandbox;

namespace Apss.Tests.Agent;

public sealed class AgentRunnerCleanupTests : IDisposable
{
    private readonly TempDir _output = new();

    public void Dispose() => _output.Dispose();

    [Fact]
    public async Task Run_cancelled_during_create_removes_the_container_by_name_with_a_live_token()
    {
        var runtime = new CancelledCreateRuntime();
        var runner = new AgentRunner(runtime, Options(), TimeProvider.System);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(Request("r1"), cts.Token));

        Assert.Equal(["apss-run-r1"], runtime.Removed);
        Assert.False(runtime.RemoveTokenWasCancelled);
    }

    private AgentRunRequest Request(string runId) => new(
        runId, "Do the thing.", new Workspace("/nonexistent", "agent/t1", "abc", runId, "t1"), "test-token",
        Path.Combine(_output.Path, "transcript.jsonl"), Path.Combine(_output.Path, "stderr.log"));

    private static AgentRunnerOptions Options() => new(
        "apss/fake-claude:test", "apss-sandbox", "http://apss-proxy:3128", "/nonexistent", "claude-sonnet-5-5",
        30, 2m, 536870912, 1, TimeSpan.FromSeconds(60));

    private sealed class CancelledCreateRuntime : ISandboxRuntime
    {
        public List<string> Removed { get; } = [];

        public bool RemoveTokenWasCancelled { get; private set; }

        public Task<SandboxHandle> StartAsync(SandboxSpec spec, CancellationToken ct)
        {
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
            return Task.CompletedTask;
        }
    }
}
