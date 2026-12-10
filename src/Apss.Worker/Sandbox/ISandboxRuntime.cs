namespace Apss.Worker.Sandbox;

public sealed record SandboxHandle(string ContainerId);

public sealed record SandboxExit(long ExitCode);

public interface ISandboxRuntime
{
    Task<SandboxHandle> StartAsync(SandboxSpec spec, CancellationToken ct);

    IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxHandle handle, CancellationToken ct);

    Task<SandboxExit> WaitAsync(SandboxHandle handle, CancellationToken ct);

    Task RemoveAsync(SandboxHandle handle, CancellationToken ct);
}
