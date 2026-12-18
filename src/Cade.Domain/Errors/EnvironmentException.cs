namespace Cade.Domain.Errors;

public abstract class EnvironmentException(string message, Exception? innerException = null)
    : CadeException(message, innerException);
