using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record Lease(TaskKey TaskKey, int Attempt, string Holder);
