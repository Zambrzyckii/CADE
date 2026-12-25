using Cade.Application.Ports;

namespace Cade.Application.Runs.Events;

public sealed class NoRunEvents : IRunEvents
{
    public void Publish(RunEvent runEvent)
    {
    }
}
