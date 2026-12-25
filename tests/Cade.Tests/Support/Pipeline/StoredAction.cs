using Cade.Application.Outbox;

namespace Cade.Tests.Support.Pipeline;

internal sealed record StoredAction(int Seq, OutboxActionType Type, object Payload);
