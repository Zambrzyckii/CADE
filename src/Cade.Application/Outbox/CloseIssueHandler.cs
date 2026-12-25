using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public sealed class CloseIssueHandler(IRepositoryHost host) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.CloseIssue;

    /// <summary>
    /// The search for the marker finds the comment of an earlier try that crashed before it closed the issue.
    /// So that comment is not posted again.
    /// </summary>
    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (CloseIssuePayload)action.Payload;
        var issue = await host.FindIssueAsync(payload.Repository, payload.Number, secrets, ct)
            ?? throw new StateChangedException($"Issue {payload.Repository}#{payload.Number} does not exist or is gone.");
        if (issue.State == IssueState.Closed)
        {
            return new OutboxResult.Done();
        }

        if (CommentChecks.Check(payload.Comment, secrets) is { } refusal)
        {
            throw new OutboxRefusedException(refusal.Message);
        }

        var marker = OutboxMarker.ForKey(action.IdempotencyKey);
        if (await host.FindCommentAsync(payload.Repository, payload.Number, marker, secrets, ct) is null)
        {
            await host.CreateCommentAsync(
                payload.Repository, payload.Number, $"{payload.Comment}\n\n{marker}", secrets, ct);
        }

        await host.CloseIssueAsync(payload.Repository, payload.Number, secrets, ct);
        return new OutboxResult.Done();
    }
}
