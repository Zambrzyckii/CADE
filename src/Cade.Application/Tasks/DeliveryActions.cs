using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Domain.Repositories;

namespace Cade.Application.Tasks;

public static class DeliveryActions
{
    private const string GatePurpose = "gate";

    public static IReadOnlyList<NewOutboxAction> For(Attempt attempt)
    {
        var implement = attempt.Implement ?? throw Missing("run report");
        var head = attempt.LatestRun ?? throw Missing("run report");
        var workspace = head.Workspace ?? throw Missing("workspace");
        var commit = head.Commit ?? throw Missing("commit");
        var record = implement.Record;
        var agent = record.Telemetry ?? throw Missing("agent result");
        var gate = attempt.Gate ?? throw Missing("gate result");

        var (spec, repository) = (attempt.Task.Spec, attempt.Task.Repository);
        var body = PullRequestBody.Build(
            spec, attempt.Task.Issue, attempt.Changes, record.Identity with { BaseCommit = attempt.BaseCommit }, record.Provenance, agent,
            [.. LadderNotes.For(attempt), .. attempt.Notes]);
        var pullRequest = IssueTarget.PullRequestFor(workspace.Branch);
        var (decided, other) = gate.IsRoutine ? (AgentLabels.Routine, AgentLabels.NeedsDecision) : (AgentLabels.NeedsDecision, AgentLabels.Routine);
        return
        [
            new NewOutboxAction(
                OutboxActionType.PushBranch,
                new PushBranchPayload(
                    repository, workspace.Location, workspace.Branch, workspace.BaseCommit, commit, attempt.Continues is not null)),
            new NewOutboxAction(
                OutboxActionType.OpenPullRequest,
                new OpenPullRequestPayload(
                    new PullRequestDraft(repository, workspace.Branch, attempt.Task.BaseBranch, spec.Title, body),
                    attempt.Continues is not null,
                    attempt.Continues?.Number)),
            new NewOutboxAction(
                OutboxActionType.AddLabels, new AddLabelsPayload(repository, pullRequest, [decided, AgentLabels.AwaitingOwner]), GatePurpose),
            new NewOutboxAction(OutboxActionType.RemoveLabels, new RemoveLabelsPayload(repository, pullRequest, [other]), GatePurpose),
            new NewOutboxAction(
                OutboxActionType.PostComment,
                new PostCommentPayload(repository, pullRequest, GateComment.For(gate, attempt.Proposal)),
                GatePurpose),
        ];
    }

    private static InvalidOperationException Missing(string fact) =>
        new($"The attempt has no {fact} to deliver. The running stage must record it.");
}
