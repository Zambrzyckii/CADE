namespace Cade.Domain.Errors;

public sealed class PushRejectedException(string message) : StateChangedException(message);
