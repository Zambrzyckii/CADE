using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public interface IOutboxHandler
{
    OutboxActionType Type { get; }

    // Must be safe to run again after a crash at any point.
    Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct);
}
