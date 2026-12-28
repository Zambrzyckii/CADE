using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Comments;

public sealed class PostOwnerCommentHandler(IItemHost items, IRepositoryHost host) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.PostOwnerComment;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (PostOwnerCommentPayload)action.Payload;
        var target = payload.Item;
        var item = await items.FindItemAsync(target, secrets, ct)
            ?? throw new OutboxRefusedException(ItemRefusals.Gone);
        if (CommentChecks.Check(payload.Text, secrets) is { } refusal)
        {
            throw new OutboxRefusedException(refusal.Message);
        }

        var marker = OutboxMarker.ForKey(action.IdempotencyKey);
        if (await host.FindCommentAsync(target.Repository, target.Number, marker, secrets, ct) is { } posted)
        {
            return new OutboxResult.CommentPosted(posted);
        }

        if (item.State != RepositoryItemState.Open)
        {
            throw new OutboxRefusedException(ItemRefusals.NotOpen);
        }

        var body = $"{payload.Text}\n\n{marker}";
        var id = await host.CreateCommentAsync(target.Repository, target.Number, body, secrets, ct);

        return new OutboxResult.CommentPosted(id);
    }
}
