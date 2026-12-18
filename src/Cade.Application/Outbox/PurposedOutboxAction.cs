namespace Cade.Application.Outbox;

public sealed record PurposedOutboxAction(OutboxActionType Type, object Payload, OutboxPurpose Purpose);
