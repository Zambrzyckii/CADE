using Cade.Application.Runs.Events;

namespace Cade.Application.Ports;

public interface IRunEventSource
{
    // Yields every event the topic holds, from its first message, and then each new one, until ct is cancelled.
    // Commits no offset, so every call starts at the first message again.
    // Skips a message that cannot be read.
    // Waits while the broker is away and goes on when it is back.
    IAsyncEnumerable<RunEvent> ReadAllAsync(CancellationToken ct);

    // False from the moment the broker stops answering until it answers again.
    bool IsReachable { get; }

    // False when no servers are named, so no event ever comes.
    bool IsConfigured { get; }
}
