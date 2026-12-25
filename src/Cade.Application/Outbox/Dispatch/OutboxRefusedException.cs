using Cade.Domain.Errors;

namespace Cade.Application.Outbox.Dispatch;

public sealed class OutboxRefusedException(string message) : StateChangedException(message);
