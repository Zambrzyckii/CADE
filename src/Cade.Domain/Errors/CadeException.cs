namespace Cade.Domain.Errors;

public abstract class CadeException(string message, Exception? innerException = null) : Exception(message, innerException);
