using Cade.Application.Ports;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public sealed class PostCommentHandler(IRepositoryHost host, IssueTargetResolver targets) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.PostComment;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (PostCommentPayload)action.Payload;
        if (CommentChecks.Check(payload.Body, secrets) is { } refusal)
        {
            throw new OutboxRefusedException(refusal.Message);
        }

        var number = await targets.NumberOfAsync(payload.Repository, payload.Target, secrets, ct);
        var marker = OutboxMarker.ForKey(action.IdempotencyKey);
        var existing = await host.FindCommentAsync(payload.Repository, number, marker, secrets, ct);
        var id = existing
            ?? await host.CreateCommentAsync(payload.Repository, number, $"{payload.Body}\n\n{marker}", secrets, ct);
        return OutboxResult.None with { CommentId = id };
    }
}
