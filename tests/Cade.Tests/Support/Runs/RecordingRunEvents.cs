using Cade.Application.Ports.Runs;
using Cade.Application.Runs.Events;

namespace Cade.Tests.Support.Runs;

public sealed class RecordingRunEvents(Func<RunEvent, bool>? fails = null) : IRunEvents
{
    public const string FailureMessage = "The port failed.";

    private readonly List<RunEvent> _published = [];

    public IReadOnlyList<RunEvent> Published => _published;

    public void Publish(RunEvent runEvent)
    {
        if (fails?.Invoke(runEvent) == true)
        {
            throw new InvalidOperationException(FailureMessage);
        }

        _published.Add(runEvent);
    }
}
