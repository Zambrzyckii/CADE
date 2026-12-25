using Cade.Domain.Errors;

namespace Cade.Application.Queue.Leases;

public sealed class LeaseLostException(Lease lease)
    : StateChangedException($"Task {lease.TaskKey} attempt {lease.Attempt} is no longer leased by {lease.Holder}.")
{
    public Lease Lease { get; } = lease;
}
