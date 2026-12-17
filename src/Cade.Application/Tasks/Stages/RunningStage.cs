using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Runs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public sealed class RunningStage(
    RunService runs, IHandoffStore handoffs, IRunEvidenceStore results, ISecretStore secrets, IWorkspaceGit git) : ITaskStage
{
    private const string QuestionPurpose = "question";
    private const int MaxFirstLineLength = 200;

    public TaskState State => TaskState.Running;

    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var task = attempt.Task;
        if (Refusal(task) is { } refusal)
        {
            return refusal;
        }

        var ran = await runs.RunAsync(RequestFor(attempt), ct);
        if (ran is not RunServiceResult.Finished { Report: var report })
        {
            return ran is RunServiceResult.OversizedPrompt oversized
                ? StageResult.Retry(
                    $"orchestrator error before the agent: {oversized.Problem}", ImplementTransitions.ErrorRetryDelay)
                : throw new InvalidOperationException($"Unknown run service result {ran.GetType().Name}.");
        }

        attempt.Implement = report;
        if (report.WorkspaceRefusal is { } refused)
        {
            return StageResult.To(TaskState.NeedsHuman, refused);
        }

        var result = await AskedAsync(attempt, report, ct) ?? ImplementTransitions.For(report);
        if (attempt.Continues is not null && result.Next == TaskState.Verifying)
        {
            var workspace = report.Workspace ?? throw new InvalidOperationException("The continuation run left no workspace.");
            attempt.PullRequestBase = git.MergeBase(workspace, task.BaseBranch);
        }

        return result;
    }

    // The pull request is read when the task is claimed. Only an open one is continued, and a closed one is started afresh
    // when an explicit retry, /retry or cade retry, came after it was closed.
    private static StageResult? Refusal(QueuedTask task) => task.PullRequest switch
    {
        { State: PullRequestState.Merged } merged =>
            StageResult.To(TaskState.NeedsHuman, $"pull request #{merged.Number} was merged before CADE continued it"),
        { State: PullRequestState.Closed, RetriedAfterFinish: false } closed =>
            StageResult.To(TaskState.NeedsHuman, $"pull request #{closed.Number} was closed before CADE continued it"),
        _ => null,
    };

    private static RunRequest RequestFor(Attempt attempt)
    {
        var task = attempt.Task;
        if (attempt.Continues is not { } continued)
        {
            return new ImplementRequest(task.Spec, task.Repository, task.BaseBranch);
        }

        return new ContinueRequest(
            task.Spec,
            task.Repository,
            task.BaseBranch,
            new ContinueInput(continued.LastPushed, FixBriefs.ForOwnerRequest(continued.Request)),
            Round: 1);
    }

    // Only a run that finished cleanly with a saved record can ask, so a failed or timed out run keeps its failure. The
    // question reaches GitHub only through the outbox, where PostCommentHandler checks it again.
    private async Task<StageResult?> AskedAsync(Attempt attempt, RunReport report, CancellationToken ct)
    {
        if (report.RecordLocation is null
            || report.Outcome is not (RunOutcome.Committed or RunOutcome.NoChanges)
            || handoffs.ReadQuestion(report.Record.Identity.Run) is not { } question)
        {
            return null;
        }

        var loaded = secrets.Read();
        if (CommentChecks.Check(QuestionComment.For(question), loaded) is { } refusal)
        {
            return StageResult.To(
                TaskState.NeedsHuman,
                refusal.Secret is { } held
                    ? $"the agent's question was refused, it held a secret ({held.Label})"
                    : $"the agent's question was refused, {refusal.Reason}");
        }

        question = loaded.Redact(question);
        await results.SaveQuestionAsync(report.Record.Identity.Run, question, ct);
        if (attempt.Task.Issue is not { } number)
        {
            return StageResult.To(TaskState.NeedsHuman, $"agent asked a question: {FirstLine(question)}");
        }

        var (repository, target) = (attempt.Task.Repository, IssueTarget.Issue(number));
        return StageResult.To(TaskState.AwaitingAnswer, "agent asked a question") with
        {
            Actions =
            [
                new NewOutboxAction(
                    OutboxActionType.PostComment, new PostCommentPayload(repository, target, QuestionComment.For(question)), QuestionPurpose),
                new NewOutboxAction(
                    OutboxActionType.AddLabels, new AddLabelsPayload(repository, target, [AgentLabels.AwaitingOwner]), QuestionPurpose),
            ],
        };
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
