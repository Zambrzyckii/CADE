using Cade.Application.Ports;

namespace Cade.Application.Runs.Events;

// The default of the port, so that no host and no test has to name a module that publishes.
public sealed class NoRunEvents : IRunEvents
{
    public void Publish(RunEvent runEvent)
    {
    }
}
