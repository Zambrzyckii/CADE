using Cade.Application.Ports.Runs;

namespace Cade.Application.Runs.Events;

public sealed class NoRunEvents : IRunEvents
{
    public void Publish(RunEvent runEvent)
    {
    }
}
