namespace Cade.Domain.Errors;

public class UnavailableException(string message, Exception? innerException = null)
    : EnvironmentException(message, innerException);
