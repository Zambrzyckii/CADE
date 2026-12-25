namespace Cade.Domain.Errors;

/// <summary>A failure that may pass when tried again.</summary>
public class TransientException(string message, Exception? innerException = null)
    : EnvironmentException(message, innerException);
