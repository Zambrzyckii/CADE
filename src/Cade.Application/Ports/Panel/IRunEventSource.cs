using Cade.Application.Runs.Events;

namespace Cade.Application.Ports.Panel;

public interface IRunEventSource
{
    // Every call starts at the first message again.
    IAsyncEnumerable<RunEvent> ReadAllAsync(CancellationToken ct);

    bool IsReachable { get; }

    bool IsConfigured { get; }
}
