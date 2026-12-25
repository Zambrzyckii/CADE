using Cade.Application.Ports;
using Cade.Domain.Issues;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

/// <summary>The only place where CADE writes the label agent.</summary>
public sealed class CreateIssueHandler(IRepositoryHost host, IOutboxStore outbox) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.CreateIssue;

    /// <summary>
    /// The search by marker finds the issue of an earlier try that crashed before the outbox recorded it.
    /// It is the result as it is, also when the owner closed it or changed its labels since.
    /// </summary>
    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (CreateIssuePayload)action.Payload;
        var dependsOn = await DependencyNumbersAsync(action.IdempotencyKey, payload.DependsOnKeys, ct);
        var marker = OutboxMarker.ForKey(action.IdempotencyKey);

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

    /// <summary>
    /// An agent wrote the title and the fields, so they get the check of a comment.
    /// They are rendered without the marker, because that check refuses a text that holds one.
    /// </summary>
    internal static CommentRefusal? Check(
        IssueBody body, IssueNumber? parent, IReadOnlyList<IssueNumber> dependsOn, SecretSet secrets) =>
        CommentChecks.Check($"{body.Title.Value}\n\n{body.Render(null, parent, dependsOn)}", secrets);

    /// <summary>
    /// Throws for a dependency without a created issue, which is a bug in the order of the actions.
    /// The actions of a task run in the order they were written, and the children are written in creation order.
    /// </summary>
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
