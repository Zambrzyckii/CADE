using Cade.Application.Runs.Events;

namespace Cade.Application.Ports.Runs;

public interface IRunEvents
{
    // Returns at once, never throws and never waits for a network. An event that cannot be sent is dropped.
    void Publish(RunEvent runEvent);
}
