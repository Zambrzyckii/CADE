using System.Globalization;
using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Diff;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public sealed class ReviewingStep(
    RunService runs, IHarness harness, IHandoffStore handoffs, IRunResultStore results, ISecretStore secrets, IWorkspaceGit git,
    IPackageLockReader locks) : ITaskStep
{
    public TaskState Handles => TaskState.Reviewing;

    public async Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var head = attempt.LatestRun ?? throw new InvalidOperationException("The attempt has no run to review.");
        var commit = head.Commit ?? throw new InvalidOperationException("The head run made no commit to review.");
        var changes = attempt.Changes ?? throw new InvalidOperationException("The attempt has no verified change set to review.");
        var task = attempt.Task;

        var project = harness.ReadVerification(task.Repository);
        var diff = ReviewDiff.Prepare(changes, project.SizeLimit.Ignored, project.Review, ReadPackageLocks(attempt, head, commit, changes, project));
        if (diff.Cut)
        {
            return TaskStepResult.To(
                TaskState.NeedsHuman,
                string.Create(CultureInfo.InvariantCulture, $"the review diff is over {ReviewDiff.MaxBytes} bytes, CADE did not ask the reviewer"));
        }

        var review = ++attempt.Reviews;
        var request = new RunRequest(RunKind.Review, task.Spec, task.Repository, task.BaseBranch)
        {
            Review = new ReviewInput(commit, diff.Text, handoffs.Read(head.Record.Identity.Run)),
            Sequence = review,
        };

        RunReport report;
        try
        {
            report = await runs.RunAsync(request, ct);
        }
        catch (InvalidInputException error)
        {
            return TaskStepResult.To(TaskState.NeedsHuman, $"orchestrator error before review {review}: {error.Message}");
        }

        if (FollowUpTransitions.FailureOf(report, $"review {review}") is { } failure)
        {
            return failure;
        }

        var verdict = Redact(report.Record.Agent?.Verdict
            ?? throw new InvalidOperationException($"The review run {report.Record.Identity.Run} finished without a verdict."));
        await results.SaveVerdictAsync(report.Record.Identity.Run, commit, verdict, ct);

        attempt.Verdict = verdict;
        attempt.ReviewRun = report.Record.Identity.Run;
        var decision = FixPolicy.AfterReview(verdict, attempt.FixRounds);
        attempt.FixBrief = decision.Brief;
        return decision.Result;
    }

    // The lock text is agent written. A lock file that cannot be read becomes a one line note in the diff and never ends the step.
    // A missing commit or workspace is not about the text, so those exceptions end the attempt as in VerifyingStep.
    private Dictionary<string, PackageLockSummary> ReadPackageLocks(
        Attempt attempt, RunReport head, CommitId commit, ChangeSet changes, ProjectVerification project)
    {
        var summaries = new Dictionary<string, PackageLockSummary>(StringComparer.Ordinal);
        var files = ReviewDiff.PackageLocksOf(changes, project.SizeLimit.Ignored, project.Review);
        if (files.Count == 0)
        {
            return summaries;
        }

        var workspace = head.Workspace ?? throw new InvalidOperationException("The head run left no workspace to read the lock files from.");
        foreach (var file in files)
        {
            try
            {
                var before = git.ReadFile(workspace, attempt.BaseCommit, file.OldPath ?? file.Path);
                var after = git.ReadFile(workspace, commit, file.Path);
                summaries[file.Path] = PackageLockSummary.Of(locks.Compare(before, after));
            }
            catch (InvalidInputException error)
            {
                summaries[file.Path] = PackageLockSummary.Unreadable(OneLine(error.Message));
            }
        }

        return summaries;
    }

    private static string OneLine(string message) => new([.. message.Select(character => char.IsControl(character) ? ' ' : character)]);

    // The reviewer runs in a sandbox that holds the Claude token and its text is agent influenced, so the verdict is
    // redacted whole before it is stored, before FixPolicy cuts a reason and before a brief is built from it.
    private ReviewVerdict Redact(ReviewVerdict verdict)
    {
        var redact = SecretRedaction.For(secrets, SecretRedaction.WithheldReason);
        return ReviewVerdict.Create(
            verdict.Approval,
            [.. verdict.Reasons.Select(redact)],
            verdict.Recommendation,
            [.. verdict.Findings.Select(finding => new ReviewFinding(redact(finding.Text), finding.Path is null ? null : redact(finding.Path)))]);
    }
}
