using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Verification;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed class ReviewingStep(RunService runs, IHarness harness, IHandoffStore handoffs, IRunResultStore results) : ITaskStep
{
    public TaskState Handles => TaskState.Reviewing;

    public async Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var head = attempt.Head ?? throw new InvalidOperationException("The attempt has no run to review.");
        var commit = head.Commit ?? throw new InvalidOperationException("The head run made no commit to review.");
        var changes = attempt.Changes ?? throw new InvalidOperationException("The attempt has no verified change set to review.");
        var task = attempt.Task;

        var review = ++attempt.Reviews;
        var diff = ReviewDiff.Build(changes, harness.ReadVerification(task.Repository).SizeLimit.Ignored);
        var request = new RunRequest(RunKind.Review, task.Spec, task.Repository, task.BaseBranch)
        {
            Review = new ReviewInput(commit, diff, handoffs.Read(head.Record.Identity.Run)),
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

        if (FollowUpOutcomes.FailureOf(report, $"review {review}") is { } failure)
        {
            return failure;
        }

        var verdict = report.Record.Agent?.Verdict
            ?? throw new InvalidOperationException($"The review run {report.Record.Identity.Run} finished without a verdict.");
        await results.SaveVerdictAsync(report.Record.Identity.Run, commit, verdict, ct);

        attempt.Verdict = verdict;
        var decision = FixPolicy.AfterReview(verdict, attempt.FixRounds);
        attempt.FixBrief = decision.Brief;
        return decision.Result;
    }
}
