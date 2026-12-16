using Cade.Application.Delivery;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Application.Runs;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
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

    public RunReport? LatestRun => Fixes.Count > 0 ? Fixes[^1] : Implement;

    // Set only while the pull request is open. A pull request that was closed and is started afresh after /retry is a plain attempt.
    public ContinuedPullRequest? Continues => Task.PullRequest is { State: PullRequestState.Open } open ? open : null;

    // The merge base of the branch and the base branch, set by the implement step of a continuation.
    public CommitId? PullRequestBase { get; set; }

    // The commit the first workspace of the attempt started at. On a continuation that is the branch tip, with the owner's commits.
    public CommitId StartCommit =>
        Implement?.Workspace?.BaseCommit ?? throw new InvalidOperationException("The attempt has no implement workspace to take its base commit from.");

    public CommitId BaseCommit => PullRequestBase ?? StartCommit;

    public int FixRounds { get; set; }

    public int Verifications { get; set; }

    public int Reviews { get; set; }

    public bool SizeRoundUsed { get; set; }

    public string? FixBrief { get; set; }

    public ChangeSet? Changes { get; set; }

    // Set on a continuation: the change from the branch tip at the start of the attempt, without the owner's commits.
    public ChangeSet? AgentChanges { get; set; }

    public VerificationReport? Verification { get; set; }

    public ReviewVerdict? Verdict { get; set; }

    public RunId? ReviewRun { get; set; }

    public GateResult? Gate { get; set; }

    public MergeProposal? Proposal { get; set; }

    public List<StageNote> Notes { get; } = [];

    public bool AgentStarted => Implement?.Record.Telemetry is not null;
}
