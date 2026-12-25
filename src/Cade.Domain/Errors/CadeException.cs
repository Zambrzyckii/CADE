namespace Cade.Domain.Errors;

/// <summary>
/// A failure is a bug, bad input from a human, or the world not being as CADE expected, and its base type says which.
/// A bug is an InvalidOperationException, ArgumentException or ArgumentOutOfRangeException.
/// Bad input from a human is an <see cref="InvalidInputException"/>.
/// The world not being as CADE expected is an <see cref="EnvironmentException"/>, and its category says who acts next.
/// </summary>
public abstract class CadeException(string message, Exception? innerException = null) : Exception(message, innerException);
