using Cade.Domain.Repositories.Items;

namespace Cade.Application.Outbox.Comments;

public sealed record PostOwnerCommentPayload(RepositoryItemId Item, string Text);
