namespace Cade.Domain.Errors;

/// <summary>A failure that waits for a human to decide.</summary>
public class StateChangedException(string message, Exception? innerException = null)
    : EnvironmentException(message, innerException);
