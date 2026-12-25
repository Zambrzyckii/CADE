using Cade.Application.Runs.Events;

namespace Cade.Application.Ports;

public interface IRunEventSource
{
    /// <summary>
    /// Yields every event the topic holds, from its first message, and then each new one, until ct is cancelled.
    /// Every call starts at the first message again.
    /// Skips a message that cannot be read.
    /// Waits while the broker is away and goes on when it is back.
    /// </summary>
    IAsyncEnumerable<RunEvent> ReadAllAsync(CancellationToken ct);

    /// <summary>False from the moment the broker stops answering until it answers again.</summary>
    bool IsReachable { get; }

    /// <summary>False when no servers are named, so no event ever comes.</summary>
    bool IsConfigured { get; }
}
