namespace Cade.Application.Queue;

// An expected race, handled by the pipeline and the keeper. Never shown to an operator, so not a CadeException.
public sealed class LeaseLostException(Lease lease)
    : Exception($"Task {lease.TaskId} attempt {lease.Attempt} is no longer leased by {lease.Holder}.")
{
    public Lease Lease { get; } = lease;
}
