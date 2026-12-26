namespace Cade.Worker.Hosting.Loops;

/// <summary>
/// The startup sweep removes every sandbox on the host.
/// A loop that starts a sandbox outside the queue slots therefore waits for <see cref="Swept"/>.
/// A sweep that fails never completes it, and the worker stops then, so a wait must end with the stop.
/// </summary>
internal sealed class StartupSignal
{
    private readonly TaskCompletionSource _swept = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Swept => _swept.Task;

    public void CompleteSweep() => _swept.SetResult();
}
