using System.Runtime.ExceptionServices;

namespace Cade.Worker.Hosting.Loops;

internal sealed class WorkerFailure : IDisposable
{
    private readonly CancellationTokenSource _failed = new();
    private ExceptionDispatchInfo? _exception;

    public CancellationToken Token => _failed.Token;

    public void Record(Exception exception)
    {
        _exception = ExceptionDispatchInfo.Capture(exception);
        _failed.Cancel();
    }

    public void ThrowIfRecorded() => _exception?.Throw();

    public void Dispose() => _failed.Dispose();
}
