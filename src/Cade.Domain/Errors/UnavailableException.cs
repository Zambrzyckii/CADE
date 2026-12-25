namespace Cade.Domain.Errors;

/// <summary>A failure that waits for an operator to fix the machine.</summary>
public class UnavailableException(string message, Exception? innerException = null)
    : EnvironmentException(message, innerException);
