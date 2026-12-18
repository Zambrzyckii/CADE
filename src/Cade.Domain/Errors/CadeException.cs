namespace Cade.Domain.Errors;

// A failure is a bug, bad input from a human, or the world not being as CADE expected, and its base type says which.
// A bug is an InvalidOperationException, ArgumentException or ArgumentOutOfRangeException, and only a loop boundary catches it.
// Bad input from a human is an InvalidInputException, which the command host prints without a stack.
// The world not being as CADE expected is an EnvironmentException, and its category says who acts next.
// A TransientException may pass when tried again.
// A StateChangedException waits for a human to decide.
// An UnavailableException waits for an operator to fix the machine.
// A StoredDataException waits for an operator to inspect the stored row it names.
// A named failure, such as PushRejectedException or LeaseLostException, derives from the category that fits it.
// The task pipeline requeues a TransientException, only logs a LeaseLostException and sends every other category to needs_human.
// The outbox dispatcher retries a TransientException and fails every other category without a retry.
// What the agent writes is data, parsed into a null or a result case, and never thrown.
public abstract class CadeException(string message, Exception? innerException = null) : Exception(message, innerException);
