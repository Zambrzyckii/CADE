using Cade.Application.Runs.Events;

namespace Cade.Application.Ports;

public interface IRunEvents
{
    // Takes one event of a run for the live view and returns at once.
    // Never throws and never waits for a network.
    // An event that cannot be sent is dropped.
    void Publish(RunEvent runEvent);
}
