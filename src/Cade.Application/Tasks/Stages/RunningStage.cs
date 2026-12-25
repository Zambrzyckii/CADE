using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds.Plan;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public sealed class RunningStage(
    RunService runs, IHandoffStore handoffs, IRunEvidenceStore results, ISecretStore secrets, IWorkspaceGit git,
    IDeliveryLedger deliveryLedger) : ITaskStage
{
    private const int MaxFirstLineLength = 200;

    internal const string EpicWithoutIssue = "an epic is split only from an issue, open it as an issue with the label agent";
    internal const string SplitProposed = "split proposed, waiting for /approve or /reject";

    internal static readonly OutboxPurpose QuestionPurpose = OutboxPurpose.For("question");

    public TaskState State => TaskState.Running;

    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var task = attempt.Task;
        if (task.Spec.Kind == TaskKind.Epic)
        {
            return await PlanAsync(attempt, ct);
        }

        if (attempt.Start is AttemptStart.Refused refused)
        {
            return new StageResult.Transition(TaskState.NeedsHuman, refused.Reason);
        }

        var ran = await runs.RunAsync(RequestFor(attempt), ct);
        if (ran is not RunServiceResult.Finished { Report: var report })
        {
            return NotFinished(ran);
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

    /// <summary>
    /// An epic never has a pull request, so it is planned whatever its start says.
    /// The refused problems of the previous attempt go back to the planner once.
    /// </summary>
    private async Task<StageResult> PlanAsync(Attempt attempt, CancellationToken ct)
    {
        var task = attempt.Task;
        if (task.SplitRejections >= SplitDecision.MaxRejections)
        {
            return new StageResult.Transition(TaskState.NeedsHuman, PlanTransitions.RejectedTwice);
        }

        if (task.Issue is not { } number)
        {
            return new StageResult.Transition(TaskState.NeedsHuman, EpicWithoutIssue);
        }

        var problems = attempt.Lease.Attempt > 1
            ? (await results.ReadAttemptAsync(task.Key, attempt.Lease.Attempt - 1, ct)).SplitProblems
            : null;
        var feedback = problems is { Count: > 0 } ? string.Join('\n', problems.Select(problem => $"- {problem}")) : null;
        var ran = await runs.RunAsync(
            new PlanRequest(task.Spec, task.Repository, task.BaseBranch, attempt.Lease, new PlanInput(feedback)), ct);
        if (ran is not RunServiceResult.Finished { Report: var report })
        {
            return NotFinished(ran);
        }

        attempt.Implement = report;
        var run = report.Record.Identity.Run;
        if (report is
            { Save: SaveResult.Saved, Outcome: RunOutcome.Planned, Record.Telemetry: { Answer: SplitAnswer answer } telemetry })
        {
            var redacted = Redact(answer, secrets.Read());
            await results.SaveSplitAsync(run, redacted, ct);
            report = report with { Record = report.Record with { Telemetry = telemetry with { Answer = redacted } } };
        }

        return PlanTransitions.For(report, feedback is not null, proposal => Propose(task.Repository, number, proposal, run));
    }

    private static StageResult.Requeue NotFinished(RunServiceResult ran) =>
        ran is RunServiceResult.OversizedPrompt oversized
            ? new StageResult.Requeue(
                $"orchestrator error before the agent: {oversized.Problem}", ImplementTransitions.ErrorRetryDelay,
                SpendsAttempt: true)
            : throw new InvalidOperationException($"Unknown run service result {ran.GetType().Name}.");

    /// <summary>
    /// The planner runs in a sandbox that holds the Claude token, so its answer is redacted whole before any use.
    /// A redaction that breaks a rule of the split refuses it.
    /// </summary>
    private static SplitAnswer Redact(SplitAnswer answer, SecretSet loaded)
    {
        if (answer is not SplitAnswer.Accepted { Proposal: var proposal })
        {
            return answer is SplitAnswer.Refused refused
                ? new SplitAnswer.Refused([.. refused.Problems.Select(loaded.Redact)])
                : throw new InvalidOperationException($"Unknown split answer {answer.GetType().Name}.");
        }

        var children = new List<SplitChild>();
        foreach (var child in proposal.Children)
        {
            var body = child.Body;
            if (!TaskTitle.TryParse(loaded.Redact(body.Title.Value), out var title, out var rule))
            {
                return new SplitAnswer.Refused([$"a title held a secret and its redacted form is invalid, {rule}"]);
            }

            children.Add(child with
            {
                Body = body with
                {
                    Title = title,
                    Goal = loaded.Redact(body.Goal),
                    AcceptanceCriteria = loaded.Redact(body.AcceptanceCriteria),
                    Area = body.Area is null ? null : loaded.Redact(body.Area),
                    OutOfScope = body.OutOfScope is null ? null : loaded.Redact(body.OutOfScope),
                },
            });
        }

        return SplitProposal.TryCreate(children, out var redacted, out var problems)
            ? new SplitAnswer.Accepted(redacted)
            : new SplitAnswer.Refused(problems);
    }

    private StageResult.Propose Propose(RepositoryId repository, IssueNumber number, SplitProposal proposal, RunId run)
    {
        var target = IssueTarget.Issue(number.Value);
        var comment = CommentDraft.Prepare(SplitComment.For(proposal), secrets.Read(), SplitComment.Withheld);
        return new StageResult.Propose(
            new SplitDecision(proposal, run),
            SplitProposed,
            [
                new NewOutboxAction(
                    OutboxActionType.PostComment, new PostCommentPayload(repository, target, comment), SplitComment.Purpose),
                new NewOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                    SplitComment.Purpose),
            ]);
    }

    private static RunRequest RequestFor(Attempt attempt)
    {
        var task = attempt.Task;
        return attempt.Start switch
        {
            AttemptStart.Fresh => new ImplementRequest(task.Spec, task.Repository, task.BaseBranch, attempt.Lease),
            AttemptStart.ContinuePullRequest continued => new ContinueRequest(
                Spec: task.Spec,
                Repository: task.Repository,
                BaseBranch: task.BaseBranch,
                Lease: attempt.Lease,
                Continue: new ContinueInput(continued.LastPushed, BriefFor(continued)),
                Round: 1),
            _ => throw new InvalidOperationException($"Unknown attempt start {attempt.Start.GetType().Name}."),
        };
    }

    /// <summary>An external review round recorded its request as a finished brief, with every text in a fence.</summary>
    private static string BriefFor(AttemptStart.ContinuePullRequest continued) => continued.Source switch
    {
        ContinuationSource.Owner => FixBriefs.ForOwnerRequest(continued.Request),
        ContinuationSource.ExternalReview => continued.Request
            ?? throw new InvalidOperationException(
                $"The external review round of pull request #{continued.Number} recorded no request."),
        _ => throw new InvalidOperationException($"Unknown continuation source {continued.Source}."),
    };

    /// <summary>
    /// Only a run that finished cleanly with a saved record can ask, so a failed or timed out run keeps its failure.
    /// </summary>
    private async Task<StageResult> AskedAsync(Attempt attempt, RunReport report, CancellationToken ct)
    {
        if (report.Save is not SaveResult.Saved
            || report.Outcome is not (RunOutcome.Committed or RunOutcome.NoChanges)
            || handoffs.ReadQuestion(report.Record.Identity.Run) is not { } question)
        {
            return await NotAskedAsync(attempt, report, ct);
        }

        var loaded = secrets.Read();
        question = loaded.Redact(question);
        await results.SaveQuestionAsync(report.Record.Identity.Run, question, ct);
        if (attempt.Task.Issue is not { } number)
        {
            return new StageResult.Transition(
                TaskState.NeedsHuman, $"agent asked a question: {Text.FirstLine(question, MaxFirstLineLength)}");
        }

        var (repository, target) = (attempt.Task.Repository, IssueTarget.Issue(number.Value));
        var comment = CommentDraft.Prepare(QuestionComment.For(question), loaded, QuestionComment.Withheld);
        return new StageResult.Transition(
            TaskState.AwaitingAnswer,
            "agent asked a question",
            [
                new NewOutboxAction(
                    OutboxActionType.PostComment, new PostCommentPayload(repository, target, comment), QuestionPurpose),
                new NewOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                    QuestionPurpose),
            ]);
    }

    /// <summary>
    /// After an external review that needed no change the pull request is as the owner got it, so nothing waits for a human.
    /// </summary>
    private async Task<StageResult> NotAskedAsync(Attempt attempt, RunReport report, CancellationToken ct) =>
        report is { Save: SaveResult.Saved, Outcome: RunOutcome.NoChanges }
        && attempt.Start is AttemptStart.ContinuePullRequest { Source: ContinuationSource.ExternalReview }
            ? ReviewRoundTransitions.NoChangeFor(attempt, await deliveryLedger.MergeStateOfAsync(attempt.Task.Key, ct))
            : ImplementTransitions.For(report);
}
