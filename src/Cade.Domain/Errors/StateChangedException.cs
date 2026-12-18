namespace Cade.Domain.Errors;

public class StateChangedException(string message, Exception? innerException = null)
    : EnvironmentException(message, innerException);
