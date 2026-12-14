using System.Globalization;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed class PolicyGateStep(IHarness harness, IAutonomyPolicy autonomy, ISecretStore secrets) : ITaskStep
{
    private const string HoldPurpose = "workflow-hold";
    private const string PatchWithheld = "patch withheld because the secrets could not be loaded";

    public TaskState Handles => TaskState.Gated;

    public Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var changes = attempt.Changes ?? throw Missing("verified change set");
        var report = attempt.Verification ?? throw Missing("verification report");
        var verdict = attempt.Verdict ?? throw Missing("review verdict");
        var reviewRun = attempt.ReviewRun ?? throw Missing("review run");
        var task = attempt.Task;

        GateResult gate;
        try
        {
            gate = PolicyGate.Evaluate(
                task.Spec, task.Labels, changes, report, harness.ReadPolicy(task.Repository),
                harness.ReadVerification(task.Repository).SizeLimit.Ignored);
        }
        catch (InvalidInputException error)
        {
            return Task.FromResult(TaskStepResult.To(TaskState.NeedsHuman, $"orchestrator error before the policy gate: {error.Message}"));
        }

        attempt.Gate = gate;
        if (gate.Holds)
        {
            return Task.FromResult(Held(task, gate));
        }

        var level = autonomy.LevelFor(task.Repository, AutonomyAction.Merge, gate.Category);
        attempt.Proposal = new MergeProposal(gate.Category, verdict.Recommendation, reviewRun);
        var fired = gate.Routine
            ? "no rule fired"
            : string.Create(CultureInfo.InvariantCulture, $"{gate.Fired.Count} rules fired");
        attempt.Notes.Add(StepNote.Trusted("Policy gate", $"{gate.Category}, {fired}, level {level}"));
        return Task.FromResult(TaskStepResult.To(TaskState.Delivering));
    }

    // The patch is agent text that reaches an issue comment, so it is redacted before the comment is built.
    private TaskStepResult Held(QueuedTask task, GateResult gate)
    {
        if (task.Issue is not { } number)
        {
            return TaskStepResult.To(TaskState.NeedsHuman, "the change touches workflow files, CADE never pushes them");
        }

        var redact = SecretRedaction.For(secrets, PatchWithheld);
        var held = gate.HeldWorkflows.Select(change => change with { Patch = redact(change.Patch) }).ToArray();
        var target = IssueTarget.Issue(number);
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
                    new PostCommentPayload(task.Repository, target, WorkflowHoldComment.For(held)),
                    HoldPurpose),
            ],
        };
    }

    private static InvalidOperationException Missing(string fact) =>
        new($"The attempt has no {fact} for the policy gate. The earlier steps must record it.");
}
