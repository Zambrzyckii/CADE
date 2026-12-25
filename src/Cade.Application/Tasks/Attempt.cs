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

    public RunReport RequiredImplement => Implement ?? throw Missing("implement run");

    public List<RunReport> Fixes { get; } = [];

    public RunReport? LatestRun => Fixes.Count > 0 ? Fixes[^1] : Implement;

    public RunReport RequiredLatestRun => LatestRun ?? throw Missing("latest run");

    public CommitId RequiredCommit => RequiredLatestRun.Commit ?? throw Missing("commit");

    public AttemptStart Start => Task.Start;

    /// <summary>
    /// A fix round of a continuation takes the sequence after its round, because the continue run is fix sequence 1.
    /// </summary>
    public int NextSequence(RunKind kind, int round) =>
        kind == RunKind.Fix && Start is AttemptStart.ContinuePullRequest ? round + 1 : round;

    /// <summary>
    /// False for a continuation the owner asked for, which leaves the open decision as it is.
    /// An external review round proposes again, because the owner has not decided on the commit it makes.
    /// </summary>
    public bool MakesProposal => Start is not AttemptStart.ContinuePullRequest { Source: ContinuationSource.Owner };

    /// <summary>The merge base of the branch and the base branch, and null unless the attempt continues a pull request.</summary>
    public CommitId? PullRequestBase { get; set; }

    /// <summary>
    /// The commit that the first workspace of the attempt started at.
    /// On a continuation that is the branch tip, with the owner's commits.
    /// </summary>
    public CommitId StartCommit => Implement?.Workspace?.BaseCommit ?? throw Missing("implement workspace");

    public CommitId BaseCommit => PullRequestBase ?? StartCommit;

    public int FixRounds { get; set; }

    public int Verifications { get; set; }

    public int Reviews { get; set; }

    public bool SizeRoundUsed { get; set; }

    public string? FixBrief { get; set; }

    public string RequiredFixBrief => FixBrief ?? throw Missing("fix brief");

    public ChangeSet? Changes { get; set; }

    public ChangeSet RequiredChanges => Changes ?? throw Missing("verified change set");

    /// <summary>
    /// What the agent changed in this attempt.
    /// On a continuation that is the change since the branch tip at the start of the attempt, without the owner's commits.
    /// Otherwise it equals <see cref="Changes"/>.
    /// </summary>
    public ChangeSet? OwnChanges { get; set; }

    public ChangeSet RequiredOwnChanges => OwnChanges ?? throw Missing("own change set");

    public VerificationReport? Verification { get; set; }

    public VerificationReport RequiredVerification => Verification ?? throw Missing("verification report");

    public ReviewVerdict? Verdict { get; set; }

    public ReviewVerdict RequiredVerdict => Verdict ?? throw Missing("review verdict");

    public RunId? ReviewRun { get; set; }

    public RunId RequiredReviewRun => ReviewRun ?? throw Missing("review run");

    public GateResult? Gate { get; set; }

    public GateResult RequiredGate => Gate ?? throw Missing("gate result");

    public MergeProposal? Proposal { get; set; }

    public List<StageNote> Notes { get; } = [];

    public bool AgentStarted => Implement?.Record.Telemetry is not null;

    internal static InvalidOperationException Missing(string fact) =>
        new($"The attempt has no {fact}, an earlier stage must record it.");
}
