using Cade.Application.Delivery.PullRequests;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Queue;
using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Tasks;

public static class DeliveryActions
{
    internal static readonly OutboxPurpose GatePurpose = OutboxPurpose.For("gate");

    public static IReadOnlyList<NewOutboxAction> For(Attempt attempt)
    {
        var implement = attempt.RequiredImplement;
        var head = attempt.RequiredLatestRun;
        var workspace = head.Workspace ?? throw Attempt.Missing("workspace");
        var commit = attempt.RequiredCommit;
        var record = implement.Record;
        var agent = record.Telemetry ?? throw Attempt.Missing("agent result");
        var gate = attempt.RequiredGate;

        var (spec, repository) = (attempt.Task.Spec, attempt.Task.Repository);
        var continued = attempt.Start as AttemptStart.ContinuePullRequest;
        var body = PullRequestBody.Build(
            task: spec,
            issue: attempt.Task.Issue?.Value,
            changes: attempt.Changes,
            identity: record.Identity with { BaseCommit = attempt.BaseCommit },
            provenance: record.Provenance,
            agent: agent,
            notes: [.. LadderNotes.For(attempt), .. attempt.Notes]);
        var draft = new PullRequestDraft(repository, workspace.Branch, attempt.Task.BaseBranch, spec.Title, body);
        var pullRequest = IssueTarget.PullRequestFor(workspace.Branch);
        var (decided, other) = gate.IsRoutine
            ? (WritableLabel.Routine, WritableLabel.NeedsDecision)
            : (WritableLabel.NeedsDecision, WritableLabel.Routine);
        return
        [
            new NewOutboxAction(
                OutboxActionType.PushBranch,
                new PushBranchPayload(
                    Repository: repository,
                    Workspace: workspace.Location,
                    Branch: workspace.Branch,
                    BaseCommit: workspace.BaseCommit,
                    Commit: commit,
                    Mode: continued is null ? PushMode.Force : PushMode.FastForward)),
            new NewOutboxAction(
                OutboxActionType.OpenPullRequest,
                continued is null
                    ? new OpenPullRequestPayload(draft)
                    : new UpdatePullRequestPayload(draft, continued.Number.Value)),
            new NewOutboxAction(
                OutboxActionType.AddLabels,
                new AddLabelsPayload(repository, pullRequest, [decided, WritableLabel.AwaitingOwner]),
                GatePurpose),
            new NewOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(repository, pullRequest, [other]),
                GatePurpose),
            new NewOutboxAction(
                OutboxActionType.PostComment,
                new PostCommentPayload(repository, pullRequest, GateComment.For(gate, attempt.Proposal)),
                GatePurpose),
        ];
    }
}
