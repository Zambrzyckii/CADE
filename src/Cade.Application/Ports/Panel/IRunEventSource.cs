using Cade.Application.Runs.Events;

namespace Cade.Application.Ports.Panel;

public interface IRunEventSource
{
    /// <summary>Every call starts at the first message again.</summary>
    IAsyncEnumerable<RunEvent> ReadAllAsync(CancellationToken ct);

    bool IsReachable { get; }

    bool IsConfigured { get; }
}
