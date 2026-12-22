using Cade.Application.Ports;
using Cade.Domain.Issues;
using Cade.Domain.Planning;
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

        // An issue with the marker is the create of an earlier try that crashed before the outbox recorded it. The owner may
        // have closed it or changed its labels since.
        if (await host.FindIssueByMarkerAsync(payload.Repository, marker, secrets, ct) is { } earlier)
        {
            return new OutboxResult.IssueCreated(earlier);
        }

        if (Check(payload.Body, payload.Parent, dependsOn, secrets) is { } refusal)
        {
            throw new OutboxRefusedException(refusal.Message);
        }

        var body = payload.Body.Render(marker, payload.Parent, dependsOn);
        var number = await host.CreateIssueAsync(
            payload.Repository, new IssueDraft(payload.Body.Title.Value, body, [payload.Label.LabelName]), secrets, ct);
        return new OutboxResult.IssueCreated(number);
    }

    // An agent wrote the title and the fields, so they are checked as a comment is, without the marker that the check
    // refuses.
    internal static CommentRefusal? Check(
        IssueBody body, IssueNumber? parent, IReadOnlyList<IssueNumber> dependsOn, SecretSet secrets) =>
        CommentChecks.Check($"{body.Title.Value}\n\n{body.Render(null, parent, dependsOn)}", secrets);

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
