namespace Cade.Application.Queue.Leases;

public sealed record Claim(QueuedTask Task, Lease Lease);
