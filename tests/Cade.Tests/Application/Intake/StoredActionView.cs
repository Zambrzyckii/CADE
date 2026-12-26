using Cade.Application.Outbox;

namespace Cade.Tests.Application.Intake;

internal sealed record StoredActionView(string Key, OutboxActionType Type, object Payload);
