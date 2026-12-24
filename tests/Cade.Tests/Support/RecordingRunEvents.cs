using Cade.Application.Ports;
using Cade.Application.Runs.Events;

namespace Cade.Tests.Support;

public sealed class RecordingRunEvents(Func<RunEvent, bool>? fails = null) : IRunEvents
{
    private readonly List<RunEvent> _published = [];

    public IReadOnlyList<RunEvent> Published => _published;

    public void Publish(RunEvent runEvent)
    {
        if (fails?.Invoke(runEvent) == true)
        {
            throw new InvalidOperationException("The port failed.");
        }

        _published.Add(runEvent);
    }
}
