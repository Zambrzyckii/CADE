namespace Cade.Application.Outbox;

public sealed class OutboxRefusedException(string message) : Exception(message);
