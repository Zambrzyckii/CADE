using Cade.Domain.Tasks;

namespace Cade.Application.Queue.Leases;

public sealed record Lease(TaskKey TaskKey, int Attempt, string Holder);
