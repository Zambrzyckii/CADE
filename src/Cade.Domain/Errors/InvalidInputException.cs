namespace Cade.Domain.Errors;

public sealed class InvalidInputException(
    string message, Exception? innerException = null) : CadeException(message, innerException);
