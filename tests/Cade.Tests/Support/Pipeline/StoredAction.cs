using Cade.Application.Outbox;

namespace Cade.Tests.Support.Pipeline;

public sealed record StoredAction(int Seq, OutboxActionType Type, object Payload);
