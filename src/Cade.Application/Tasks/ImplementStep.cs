using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed class ImplementStep(RunService runs, IHandoffStore handoffs, IRunResultStore results, ISecretStore secrets) : ITaskStep
{
    private const string QuestionPurpose = "question";
    private const int MaxFirstLineLength = 200;

    public TaskState Handles => TaskState.Running;

    public async Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var task = attempt.Task;
        var report = attempt.Implement = await runs.RunAsync(
            new RunRequest(RunKind.Implement, task.Spec, task.Repository, task.BaseBranch), ct);
        return await AskedAsync(attempt, report, ct) ?? ImplementOutcomes.For(report);
    }

    // Only a run that finished cleanly with a saved record can ask, so a failed or timed out run keeps its failure. The
    // question reaches GitHub only through the outbox, where PostCommentHandler checks it again.
    private async Task<TaskStepResult?> AskedAsync(Attempt attempt, RunReport report, CancellationToken ct)
    {
        if (report.RecordLocation is null
            || report.Outcome is not (RunOutcome.Committed or RunOutcome.NoChanges)
            || handoffs.ReadQuestion(report.Record.Identity.Run) is not { } question)
        {
            return null;
        }

        var loaded = secrets.Load();
        if (CommentRules.Check(QuestionComment.For(question), loaded) is { } refusal)
        {
            return TaskStepResult.To(
                TaskState.NeedsHuman,
                refusal.Secret is { } held
                    ? $"the agent's question held a secret ({held.Label}), it was not posted"
                    : $"the agent's question could not be posted, {refusal.Reason}");
        }

        question = loaded.Redact(question);
        await results.SaveQuestionAsync(report.Record.Identity.Run, question, ct);
        if (attempt.Task.Issue is not { } number)
        {
            return TaskStepResult.To(TaskState.NeedsHuman, $"agent asked a question: {FirstLine(question)}");
        }

        var (repository, target) = (attempt.Task.Repository, IssueTarget.Issue(number));
        return TaskStepResult.To(TaskState.AwaitingAnswer, "agent asked a question") with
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
