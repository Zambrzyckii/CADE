using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public interface IOutboxHandler
{
    OutboxActionType Type { get; }

    /// <summary>Must be safe to repeat, because an action runs again after a crash at any point.</summary>
    Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct);
}
