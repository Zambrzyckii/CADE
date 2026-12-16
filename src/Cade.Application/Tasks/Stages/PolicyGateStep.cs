using System.Globalization;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public sealed class PolicyGateStep(IHarness harness, IAutonomyPolicy autonomy, ISecretStore secrets, ITaskQueue queue) : ITaskStep
{
    private const string HoldPurpose = "workflow-hold";

    public TaskState Handles => TaskState.Gated;

    public async Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var changes = attempt.Changes ?? throw Missing("verified change set");
        var report = attempt.Verification ?? throw Missing("verification report");
        var verdict = attempt.Verdict ?? throw Missing("review verdict");
        var reviewRun = attempt.ReviewRun ?? throw Missing("review run");
        var task = attempt.Task;

        if (attempt.Continues is { } continued
            && await queue.MergeStateOfAsync(task.Id, ct) is { } current and not PullRequestStatus.Open)
        {
            var finished = current == PullRequestStatus.Merged ? "merged" : "closed";
            return TaskStepResult.To(TaskState.NeedsHuman, $"pull request #{continued.Number} was {finished} while CADE worked on it");
        }

        GateResult gate;
        try
        {
            gate = PolicyGate.Evaluate(
                task.Spec, task.Labels, changes, report, harness.ReadPolicy(task.Repository),
                harness.ReadVerification(task.Repository).SizeLimit.Ignored, attempt.AgentChanges);
        }
        catch (InvalidInputException error)
        {
            return TaskStepResult.To(TaskState.NeedsHuman, $"orchestrator error before the policy gate: {error.Message}");
        }

        attempt.Gate = gate;
        if (gate.Holds)
        {
            return Held(task, gate);
        }

        var level = autonomy.LevelFor(task.Repository, AutonomyAction.Merge, gate.Category);
        attempt.Proposal = attempt.Continues is null ? new MergeProposal(gate.Category, verdict.Recommendation, reviewRun) : null;
        var fired = gate.Routine
            ? "no rule fired"
            : string.Create(CultureInfo.InvariantCulture, $"{gate.Fired.Count} rules fired");
        attempt.Notes.Add(StepNote.Trusted("Policy gate", $"{gate.Category}, {fired}, level {level}"));
        return TaskStepResult.To(TaskState.Delivering);
    }

    private TaskStepResult Held(QueuedTask task, GateResult gate)
    {
        if (task.Issue is not { } number)
        {
            return TaskStepResult.To(TaskState.NeedsHuman, "the change touches workflow files, CADE never pushes them");
        }

        var target = IssueTarget.Issue(number);
        var comment = HoldComment(gate.HeldWorkflows);
        return TaskStepResult.To(TaskState.AwaitingDecision, "workflow change held") with
        {
            Actions =
            [
                new NewOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(task.Repository, target, [AgentLabels.NeedsDecision, AgentLabels.AwaitingOwner]),
                    HoldPurpose),
                new NewOutboxAction(
                    OutboxActionType.PostComment,
                    new PostCommentPayload(task.Repository, target, comment),
                    HoldPurpose),
            ],
        };
    }

    // The secrets are loaded once. The patch is redacted with them and the comment is then checked as PostCommentHandler will
    // check it, so a patch that holds the CADE marker or a secret never leaves the task waiting without a comment.
    private string HoldComment(IReadOnlyList<FileChange> held)
    {
        SecretSet loaded;
        try
        {
            loaded = secrets.Load();
        }
        catch (Exception)
        {
            return WorkflowHoldComment.Withheld("the secrets could not be loaded");
        }

        var comment = WorkflowHoldComment.For([.. held.Select(change => change with { Patch = loaded.Redact(change.Patch) })]);
        return CommentRules.Check(comment, loaded) is { } refusal ? WorkflowHoldComment.Withheld(refusal.Reason) : comment;
    }

    private static InvalidOperationException Missing(string fact) =>
        new($"The attempt has no {fact} for the policy gate. The earlier steps must record it.");
}
