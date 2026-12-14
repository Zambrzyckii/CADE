using Cade.Application.Delivery;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Application.Runs;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Application.Tasks;

public sealed class Attempt(Claim claim)
{
    public QueuedTask Task => claim.Task;

    public Lease Lease => claim.Lease;

    public RunReport? Implement { get; set; }

    public List<RunReport> Fixes { get; } = [];

    public RunReport? Head => Fixes.Count > 0 ? Fixes[^1] : Implement;

    public CommitId BaseCommit =>
        Implement?.Workspace?.BaseCommit ?? throw new InvalidOperationException("The attempt has no implement workspace to take its base commit from.");

    public int FixRounds { get; set; }

    public int Verifications { get; set; }

    public int Reviews { get; set; }

    public bool SizeRoundUsed { get; set; }

    public string? FixBrief { get; set; }

    public ChangeSet? Changes { get; set; }

    public VerificationReport? Verification { get; set; }

    public ReviewVerdict? Verdict { get; set; }

    public RunId? ReviewRun { get; set; }

    public GateResult? Gate { get; set; }

    public MergeProposal? Proposal { get; set; }

    public List<StepNote> Notes { get; } = [];

    public bool AgentStarted => Implement?.Record.Agent is not null;
}
