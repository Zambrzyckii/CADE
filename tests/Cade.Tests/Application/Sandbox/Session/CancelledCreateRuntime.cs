using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Session;

namespace Cade.Tests.Application.Sandbox.Session;

internal sealed class CancelledCreateRuntime : FakeRuntime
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
