namespace Cade.Application.Outbox;

public sealed record NewOutboxAction(OutboxActionType Type, object Payload, OutboxPurpose? Purpose = null);
