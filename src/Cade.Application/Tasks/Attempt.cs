using Cade.Application.Delivery;
using Cade.Application.Queue;
using Cade.Application.Runs;

namespace Cade.Application.Tasks;

public sealed class Attempt(Claim claim)
{
    public QueuedTask Task => claim.Task;

    public Lease Lease => claim.Lease;

    public RunReport? Implement { get; set; }

    public List<StepNote> Notes { get; } = [];

    public bool AgentStarted => Implement?.Record.Agent is not null;
}
