using Cade.Application.Intake;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public sealed class VerifyingStage(
    IHarness harness, IWorkspaceGit git, VerifierRunner verifiers, VerificationLadder ladder, IRunEvidenceStore results,
    ISecretStore secrets) : ITaskStage
{
    public TaskState State => TaskState.Verifying;

    /// <summary>
    /// The check output comes from containers that run the code of the project, so the report is redacted whole first.
    /// Its fallback is one line without a vertical bar, so a summary stays valid in the pull request body and a task reason.
    /// </summary>
    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var head = attempt.RequiredLatestRun;
        var workspace = head.Workspace ?? throw new InvalidOperationException("The head run left no workspace to verify.");
        var commit = head.Commit ?? throw new InvalidOperationException("The head run made no commit to verify.");
        var (task, repository) = (attempt.Task.Spec, attempt.Task.Repository);

        var project = harness.ReadVerification(repository);
        var sidecars = harness.ReadSidecars(repository);
        ChangeSet? agentChanges = null;
        if (attempt.Start is AttemptStart.ContinuePullRequest continued)
        {
            if (!git.IsAncestor(workspace, continued.LastPushed, commit))
            {
                return new StageResult.Transition(
                    TaskState.NeedsHuman,
                    $"the branch no longer holds the last pushed commit {continued.LastPushed.Value}, "
                    + $"the run ended at {commit.Value}");
            }

            agentChanges = git.Compare(workspace, attempt.StartCommit, commit);
        }

        var changes = git.Compare(workspace, attempt.BaseCommit, commit);
        var ownChanges = agentChanges ?? changes;
        var pending = project.Specification?.PendingFile;
        var pendingAtBase = pending is null ? null : git.ReadFile(workspace, attempt.BaseCommit, pending);
        if (pendingAtBase is FileAtCommit.Binary)
        {
            throw new InvalidInputException($"File '{pending}' at commit '{attempt.BaseCommit.Value}' is binary.");
        }

        var pendingAtHead = pending is null ? null : git.ReadFile(workspace, commit, pending);

        attempt.Verifications++;
        var run = await verifiers.RunAsync(
            new VerifierRunRequest(
                Spec: task,
                Source: workspace,
                Commit: commit,
                Project: project,
                Sidecars: sidecars,
                Sequence: attempt.Verifications),
            ct);
        var evidence = new LadderEvidence(
            Spec: task,
            Project: project,
            Changes: changes,
            OwnChanges: ownChanges,
            Checks: run.Checks,
            PendingAtBase: pendingAtBase,
            PendingAtHead: pendingAtHead);
        var report = ladder.Evaluate(run.Run, evidence)
            .Redacted(SecretRedaction.For(secrets, SecretRedaction.WithheldReason));
        await results.SaveVerificationAsync(head.Record.Identity.Run, report, ct);

        attempt.Changes = changes;
        attempt.OwnChanges = ownChanges;
        attempt.Verification = report;
        var decision = FixPolicy.AfterVerification(report, attempt.FixRounds, attempt.SizeRoundUsed);
        switch (decision)
        {
            case FixPolicyResult.StartFix fix:
                attempt.FixBrief = fix.Brief;
                attempt.SizeRoundUsed |= fix.UsesSizeRound;
                return new StageResult.Transition(TaskState.Fixing);
            case FixPolicyResult.Stop stop:
                attempt.FixBrief = null;
                return stop.Result;
            case FixPolicyResult.StopOversize oversize:
                attempt.FixBrief = null;
                return new StageResult.Transition(
                    TaskState.NeedsHuman,
                    oversize.Reason,
                    attempt.Task.Issue is { } issue
                        ? [ProposedEpic.ActionFor(repository, attempt.Task.Key, task, issue)]
                        : []);
            default:
                throw new InvalidOperationException($"Unknown fix policy result {decision.GetType().Name}.");
        }
    }
}
