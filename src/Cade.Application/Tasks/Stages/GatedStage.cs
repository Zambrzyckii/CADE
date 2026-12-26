using System.Globalization;
using Cade.Application.Delivery.PullRequests;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Tasks.Stages;

public sealed class GatedStage(
    IHarness harness, IAutonomyPolicy autonomy, ISecretStore secrets, IDeliveryLedger deliveryLedger) : ITaskStage
{
    internal static readonly OutboxPurpose HoldPurpose = OutboxPurpose.For("workflow-hold");

    public TaskState State => TaskState.Gated;

    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var changes = attempt.RequiredChanges;
        var ownChanges = attempt.RequiredOwnChanges;
        var report = attempt.RequiredVerification;
        var verdict = attempt.RequiredVerdict;
        var reviewRun = attempt.RequiredReviewRun;
        var task = attempt.Task;

        if (attempt.Start is AttemptStart.ContinuePullRequest continued)
        {
            var mergeState = await deliveryLedger.MergeStateOfAsync(task.Key, ct);
            if (mergeState is { } current and not PullRequestState.Open)
            {
                var finished = current == PullRequestState.Merged ? "merged" : "closed";
                return new StageResult.Transition(
                    TaskState.NeedsHuman, $"pull request #{continued.Number} was {finished} while CADE worked on it");
            }
        }

        GateResult gate;
        try
        {
            gate = PolicyGate.Evaluate(
                task: task.Spec,
                labels: task.Labels,
                changes: changes,
                ownChanges: ownChanges,
                report: report,
                policy: harness.ReadPolicy(task.Repository),
                sizeIgnored: harness.ReadVerification(task.Repository).SizeLimit.Ignored);
        }
        catch (InvalidInputException error)
        {
            return new StageResult.Transition(
                TaskState.NeedsHuman, $"orchestrator error before the policy gate: {error.Message}");
        }

        attempt.Gate = gate;
        if (gate.HoldsWorkflows)
        {
            return Held(task, gate);
        }

        var level = autonomy.LevelFor(task.Repository, AutonomyAction.Merge, gate.Category);
        attempt.Proposal = attempt.MakesProposal ? new MergeProposal(gate.Category, verdict.Recommendation, reviewRun) : null;
        var fired = gate.IsRoutine
            ? "no rule fired"
            : string.Create(CultureInfo.InvariantCulture, $"{gate.Fired.Count} rules fired");
        attempt.Notes.Add(StageNote.Trusted("Policy gate", $"{gate.Category}, {fired}, level {level}"));
        return new StageResult.Deliver();
    }

    private StageResult.Transition Held(QueuedTask task, GateResult gate)
    {
        if (task.Issue is not { } number)
        {
            return new StageResult.Transition(TaskState.NeedsHuman, "the change touches workflow files, CADE never pushes them");
        }

        var target = IssueTarget.Issue(number.Value);
        var comment = HoldComment(gate.HeldWorkflows);
        return new StageResult.Transition(
            TaskState.AwaitingDecision,
            "workflow change held",
            [
                new NewOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(task.Repository, target, [WritableLabel.NeedsDecision, WritableLabel.AwaitingOwner]),
                    HoldPurpose),
                new NewOutboxAction(
                    OutboxActionType.PostComment,
                    new PostCommentPayload(task.Repository, target, comment),
                    HoldPurpose),
            ]);
    }

    /// <summary>
    /// Secrets that cannot be loaded give a comment without the patch and no throw.
    /// A throw would end the hold in needs_human, where a /retry writes the same workflow change again.
    /// The patches are redacted before the fit, because a cut by lines can keep a part of a secret.
    /// </summary>
    private string HoldComment(IReadOnlyList<FileChange> held)
    {
        if (!secrets.TryRead(out var loaded, out _))
        {
            return WorkflowHoldComment.Withheld("the secrets could not be loaded");
        }

        var comment = WorkflowHoldComment.For([.. held.Select(change => change with { Patch = loaded.Redact(change.Patch) })]);
        return CommentDraft.Prepare(comment, loaded, WorkflowHoldComment.Withheld);
    }
}
