using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public sealed class RunningStage(
    RunService runs, IHandoffStore handoffs, IRunEvidenceStore results, ISecretStore secrets, IWorkspaceGit git) : ITaskStage
{
    private const int MaxFirstLineLength = 200;

    internal static readonly OutboxPurpose QuestionPurpose = OutboxPurpose.For("question");

    public TaskState State => TaskState.Running;

    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var task = attempt.Task;
        if (attempt.Start is AttemptStart.Refused refused)
        {
            return new StageResult.Transition(TaskState.NeedsHuman, refused.Reason);
        }

        var ran = await runs.RunAsync(RequestFor(attempt), ct);
        if (ran is not RunServiceResult.Finished { Report: var report })
        {
            return ran is RunServiceResult.OversizedPrompt oversized
                ? new StageResult.Requeue(
                    $"orchestrator error before the agent: {oversized.Problem}", ImplementTransitions.ErrorRetryDelay,
                    SpendsAttempt: true)
                : throw new InvalidOperationException($"Unknown run service result {ran.GetType().Name}.");
        }

        attempt.Implement = report;
        var result = await AskedAsync(attempt, report, ct);
        if (attempt.Start is AttemptStart.ContinuePullRequest && result is StageResult.Transition { Next: TaskState.Verifying })
        {
            var workspace = report.Workspace ?? throw new InvalidOperationException("The continuation run left no workspace.");
            attempt.PullRequestBase = git.MergeBase(workspace, task.BaseBranch);
        }

        return result;
    }

    private static RunRequest RequestFor(Attempt attempt)
    {
        var task = attempt.Task;
        return attempt.Start switch
        {
            AttemptStart.Fresh => new ImplementRequest(task.Spec, task.Repository, task.BaseBranch),
            AttemptStart.ContinuePullRequest continued => new ContinueRequest(
                task.Spec,
                task.Repository,
                task.BaseBranch,
                new ContinueInput(continued.LastPushed, FixBriefs.ForOwnerRequest(continued.Request)),
                Round: 1),
            _ => throw new InvalidOperationException($"Unknown attempt start {attempt.Start.GetType().Name}."),
        };
    }

    // Only a run that finished cleanly with a saved record can ask, so a failed or timed out run keeps its failure. The
    // question reaches GitHub only through the outbox, where PostCommentHandler checks it again. When the run did not ask,
    // ImplementTransitions.For gives the result.
    private async Task<StageResult> AskedAsync(Attempt attempt, RunReport report, CancellationToken ct)
    {
        if (report.Save is not SaveResult.Saved
            || report.Outcome is not (RunOutcome.Committed or RunOutcome.NoChanges)
            || handoffs.ReadQuestion(report.Record.Identity.Run) is not { } question)
        {
            return ImplementTransitions.For(report);
        }

        var loaded = secrets.Read();
        if (CommentChecks.Check(QuestionComment.For(question), loaded) is { } refusal)
        {
            return new StageResult.Transition(
                TaskState.NeedsHuman,
                refusal.Secret is { } held
                    ? $"the agent's question was refused, it held a secret ({held.Label})"
                    : $"the agent's question was refused, {refusal.Reason}");
        }

        question = loaded.Redact(question);
        await results.SaveQuestionAsync(report.Record.Identity.Run, question, ct);
        if (attempt.Task.Issue is not { } number)
        {
            return new StageResult.Transition(TaskState.NeedsHuman, $"agent asked a question: {FirstLine(question)}");
        }

        var (repository, target) = (attempt.Task.Repository, IssueTarget.Issue(number.Value));
        return new StageResult.Transition(
            TaskState.AwaitingAnswer,
            "agent asked a question",
            [
                new NewOutboxAction(
                    OutboxActionType.PostComment, new PostCommentPayload(repository, target, QuestionComment.For(question)), QuestionPurpose),
                new NewOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                    QuestionPurpose),
            ]);
    }

    private static string FirstLine(string question)
    {
        var line = question.Split('\n', 2)[0].TrimEnd('\r');
        if (line.Length <= MaxFirstLineLength)
        {
            return line;
        }

        return line[..(char.IsHighSurrogate(line[MaxFirstLineLength - 1]) ? MaxFirstLineLength - 1 : MaxFirstLineLength)];
    }
}
