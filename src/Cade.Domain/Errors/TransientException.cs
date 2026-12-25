namespace Cade.Domain.Errors;

public class TransientException(string message, Exception? innerException = null)
    : EnvironmentException(message, innerException);
