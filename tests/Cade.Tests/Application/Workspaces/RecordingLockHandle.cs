namespace Cade.Tests.Application.Workspaces;

internal sealed class RecordingLockHandle(List<string> events) : IAsyncDisposable
{
    public ValueTask DisposeAsync()
    {
        events.Add("release");
        return ValueTask.CompletedTask;
    }
}
