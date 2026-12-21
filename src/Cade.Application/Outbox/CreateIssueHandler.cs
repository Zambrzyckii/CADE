using Cade.Application.Ports;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

// The only place CADE writes the label agent. The payload cannot hold Start without the owner's approving comment.
public sealed class CreateIssueHandler(IRepositoryHost host, IOutboxStore outbox) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.CreateIssue;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (CreateIssuePayload)action.Payload;
        var dependsOn = await DependencyNumbersAsync(action.IdempotencyKey, payload.DependsOnKeys, ct);
        var marker = OutboxMarker.ForKey(action.IdempotencyKey);
        var label = payload.Label.LabelName;

        // An issue with the marker is the create of an earlier try that crashed before the outbox recorded it.
        var creator = await host.IdentityAsync(secrets, ct);
        var open = await host.ListOpenIssuesAsync(payload.Repository, label, creator, secrets, ct);
        if (open.FirstOrDefault(issue => issue.Body.Contains(marker, StringComparison.Ordinal)) is { } earlier)
        {
            return new OutboxResult.IssueCreated(new IssueNumber(earlier.Number));
        }

        // The planner wrote the title and the fields, so they are checked as a comment is, without the marker that the
        // check refuses.
        var unmarked = $"{payload.Body.Title.Value}\n\n{payload.Body.Render(null, payload.Parent, dependsOn)}";
        if (CommentChecks.Check(unmarked, secrets) is { } refusal)
        {
            throw new OutboxRefusedException(refusal.Message);
        }

        var body = payload.Body.Render(marker, payload.Parent, dependsOn);
        var number = await host.CreateIssueAsync(
            payload.Repository, new IssueDraft(payload.Body.Title.Value, body, [label]), secrets, ct);
        return new OutboxResult.IssueCreated(number);
    }

    // The claim runs the actions of a task in seq order and the children are written in creation order, so a dependency
    // without a created issue is a bug in that order.
    private async Task<IReadOnlyList<IssueNumber>> DependencyNumbersAsync(
        string key, IReadOnlyList<string> dependencyKeys, CancellationToken ct)
    {
        if (dependencyKeys.Count == 0)
        {
            return [];
        }

        var results = await outbox.ResultsOfAsync(dependencyKeys, ct);
        return
        [
            .. dependencyKeys.Select(dependency => results.GetValueOrDefault(dependency) is OutboxResult.IssueCreated created
                ? created.Number
                : throw new InvalidOperationException($"Issue action {key} ran before {dependency} finished.")),
        ];
    }
}
