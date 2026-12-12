namespace Cade.Application.Queue;

public sealed record Claim(QueuedTask Task, Lease Lease);
