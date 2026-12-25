using System.Globalization;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Runs;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Diff;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Tasks.Stages;

public sealed class ReviewingStage(
    RunService runs, IHarness harness, IHandoffStore handoffs, IRunEvidenceStore results, IFindingStore findingStore,
    ISecretStore secrets, IWorkspaceGit git, IPackageLockReader locks, ILogger<ReviewingStage> logger) : ITaskStage
{
    public TaskState State => TaskState.Reviewing;

    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var head = attempt.RequiredLatestRun;
        var commit = head.Commit ?? throw new InvalidOperationException("The head run made no commit to review.");
        var changes = attempt.RequiredChanges;
        var task = attempt.Task;

        var project = harness.ReadVerification(task.Repository);
        var diff = ReviewDiff.Prepare(
            changes, project.SizeLimit.Ignored, project.Review, ReadPackageLocks(attempt, head, commit, changes, project));
        if (diff.Cut)
        {
            return new StageResult.Transition(
                TaskState.NeedsHuman,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"the review diff is over {ReviewDiff.MaxBytes} bytes, CADE did not ask the reviewer"));
        }

        var review = ++attempt.Reviews;
        var request = new ReviewRequest(
            Spec: task.Spec,
            Repository: task.Repository,
            BaseBranch: task.BaseBranch,
            Lease: attempt.Lease,
            Review: new ReviewInput(Commit: commit, Diff: diff.Text, Handoff: handoffs.Read(head.Record.Identity.Run)),
            Round: review);

        RunServiceResult ran;
        try
        {
            ran = await runs.RunAsync(request, ct);
        }
        catch (InvalidInputException error)
        {
            return new StageResult.Transition(
                TaskState.NeedsHuman, $"orchestrator error before review {review}: {error.Message}");
        }

        if (ran is not RunServiceResult.Finished { Report: var report })
        {
            return ran is RunServiceResult.OversizedPrompt oversized
                ? new StageResult.Transition(
                    TaskState.NeedsHuman, $"orchestrator error before review {review}: {oversized.Problem}")
                : throw new InvalidOperationException($"Unknown run service result {ran.GetType().Name}.");
        }

        if (FollowUpTransitions.TryFail(report, $"review {review}", out var failure))
        {
            return failure;
        }

        var verdict = Redact(report.Record.Telemetry?.Verdict
            ?? throw new InvalidOperationException($"The review run {report.Record.Identity.Run} finished without a verdict."));
        await results.SaveVerdictAsync(report.Record.Identity.Run, commit, verdict, ct);
        await RecordFindingsAsync(task, report.Record.Identity.Run, verdict, ct);

        attempt.Verdict = verdict;
        attempt.ReviewRun = report.Record.Identity.Run;
        var decision = FixPolicy.AfterReview(verdict, attempt.FixRounds);
        switch (decision)
        {
            case FixPolicyResult.StartFix fix:
                attempt.FixBrief = fix.Brief;
                return new StageResult.Transition(TaskState.Fixing);
            case FixPolicyResult.Stop stop:
                attempt.FixBrief = null;
                return stop.Result;
            default:
                throw new InvalidOperationException($"Unknown fix policy result {decision.GetType().Name}.");
        }
    }

    // The lock text is agent written.
    // A lock file that cannot be read becomes a one line note in the diff and never ends the stage.
    // A missing commit or workspace is not about the text, so those exceptions end the attempt as in VerifyingStage.
    private Dictionary<string, PackageLockSummary> ReadPackageLocks(
        Attempt attempt, RunReport head, CommitId commit, ChangeSet changes, VerificationRules project)
    {
        var summaries = new Dictionary<string, PackageLockSummary>(StringComparer.Ordinal);
        var files = ReviewDiff.PackageLocksOf(changes, project.SizeLimit.Ignored, project.Review);
        if (files.Count == 0)
        {
            return summaries;
        }

        var workspace = head.Workspace
            ?? throw new InvalidOperationException("The head run left no workspace to read the lock files from.");
        foreach (var file in files)
        {
            var beforePath = file.Rename?.OldPath ?? file.Path;
            var before = git.ReadFile(workspace, attempt.BaseCommit, beforePath);
            if (before is FileAtCommit.Binary)
            {
                summaries[file.Path] = BinaryLock(beforePath, attempt.BaseCommit);
                continue;
            }

            var after = git.ReadFile(workspace, commit, file.Path);
            summaries[file.Path] = after is FileAtCommit.Binary
                ? BinaryLock(file.Path, commit)
                : locks.Compare(LockText(before), LockText(after));
        }

        return summaries;
    }

    private static PackageLockSummary.Unreadable BinaryLock(string path, CommitId commit) =>
        new(Text.OneLine($"File '{path}' at commit '{commit.Value}' is binary."));

    // Binary is matched before the text is read. A missing file and one that is not regular have no text.
    private static string? LockText(FileAtCommit file) => file switch
    {
        FileAtCommit.Text text => text.Content,
        FileAtCommit.Missing or FileAtCommit.NotRegular => null,
        FileAtCommit.Binary => throw new InvalidOperationException("A binary lock file got past the binary check."),
        _ => throw new InvalidOperationException($"Unknown file at commit {file.GetType().Name}."),
    };

    // A lost finding costs less than a lost review, so a failure to record them never ends the stage.
    private async Task RecordFindingsAsync(QueuedTask task, RunId run, ReviewVerdict verdict, CancellationToken ct)
    {
        try
        {
            await findingStore.RecordAsync(
                [.. verdict.Findings.Select(finding => new NewFinding.FromReviewer(
                    Run: run, Task: task.Key, Repository: task.Repository, Text: finding.Text, Path: finding.Path))],
                ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var redact = SecretRedaction.For(secrets, SecretRedaction.WithheldReason);
            Log.FindingsNotRecorded(logger, run.Value, redact(exception.Message));
        }
    }

    // The reviewer runs in a sandbox that holds the Claude token and its text is agent influenced, so the verdict is
    // redacted whole before it is stored, before FixPolicy cuts a reason and before a brief is built from it.
    private ReviewVerdict Redact(ReviewVerdict verdict)
    {
        var redact = SecretRedaction.For(secrets, SecretRedaction.WithheldReason);
        return ReviewVerdict.Create(
            verdict.Approval,
            [.. verdict.Reasons.Select(redact)],
            verdict.Recommendation,
            [.. verdict.Findings.Select(finding =>
                new ReviewFinding(redact(finding.Text), finding.Path is null ? null : redact(finding.Path)))]);
    }
}
