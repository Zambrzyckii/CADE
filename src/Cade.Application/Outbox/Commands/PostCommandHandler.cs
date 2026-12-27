using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Commands;

public sealed class PostCommandHandler(IRepositoryHost host) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.PostCommand;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (PostCommandPayload)action.Payload;
        if (CommentChecks.Check(payload.Text, secrets) is { } refusal)
        {
            throw new OutboxRefusedException(refusal.Message);
        }

        var marker = CommandMarker.ForKey(action.IdempotencyKey);
        var existing = await host.FindCommentAsync(payload.Repository, payload.Number, marker, secrets, ct);
        var id = existing
            ?? await host.CreateCommentAsync(payload.Repository, payload.Number, $"{payload.Text}\n\n{marker}", secrets, ct);
        return new OutboxResult.CommentPosted(id);
    }
}
