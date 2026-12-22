namespace Cade.Worker.Hosting;

// The startup sweep removes every sandbox on the host, so a loop that starts one outside the queue slots waits for Swept.
// A sweep that fails never completes it. The worker stops then, so a wait must end with the stop.
internal sealed class StartupSignal
{
    private readonly TaskCompletionSource _swept = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Swept => _swept.Task;

    public void CompleteSweep() => _swept.SetResult();
}
