namespace Cade.Application.Queue;

public sealed record Lease(long TaskId, int Attempt, string Holder);
