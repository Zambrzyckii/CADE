using Cade.Domain.Errors;

namespace Cade.Application.Outbox;

public sealed class OutboxRefusedException(string message) : StateChangedException(message);
