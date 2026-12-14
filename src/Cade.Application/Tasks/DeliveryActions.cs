using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Domain.Repositories;

namespace Cade.Application.Tasks;

public static class DeliveryActions
{
    public static IReadOnlyList<NewOutboxAction> For(Attempt attempt)
    {
        var implement = attempt.Implement ?? throw Missing("run report");
        var head = attempt.Head ?? throw Missing("run report");
        var workspace = head.Workspace ?? throw Missing("workspace");
        var commit = head.Commit ?? throw Missing("commit");
        var record = implement.Record;
        var agent = record.Agent ?? throw Missing("agent result");

        var (spec, repository) = (attempt.Task.Spec, attempt.Task.Repository);
        var body = PullRequestBody.Build(
            spec, attempt.Task.Issue, attempt.Changes, record.Identity, record.Provenance, agent,
            [.. LadderNotes.For(attempt), .. attempt.Notes]);
        return
        [
            new NewOutboxAction(
                OutboxActionType.PushBranch,
                new PushBranchPayload(repository, workspace.Location, workspace.Branch, workspace.BaseCommit, commit)),
            new NewOutboxAction(
                OutboxActionType.OpenPullRequest,
                new OpenPullRequestPayload(
                    new PullRequestDraft(repository, workspace.Branch, attempt.Task.BaseBranch, spec.Title, body))),
        ];
    }

    private static InvalidOperationException Missing(string fact) =>
        new($"The attempt has no {fact} to deliver. The implement step must record it.");
}
