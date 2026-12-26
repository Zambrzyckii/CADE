using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Session;

namespace Cade.Tests.Application.Sandbox.Session;

internal sealed class ScriptedRuntime : FakeRuntime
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
