using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Session;

namespace Cade.Tests.Application.Sandbox.Session;

internal sealed class ReadFailsRuntime : FakeRuntime
{
    public override Task StartAsync(SandboxSpec spec, CancellationToken ct) => Task.CompletedTask;

    public override IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct) =>
        throw new InvalidOperationException("The log stream broke.");

    public override Task<long> WaitAsync(SandboxName name, CancellationToken ct) =>
        throw new InvalidOperationException("Nothing was read.");
}
