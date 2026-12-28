using Cade.Application.Outbox.Comments;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Adapters.Postgres.Outbox.Payloads.Items;

internal sealed record PostOwnerCommentDto(string Repository, int Number, string Text)
{
    public static PostOwnerCommentDto From(PostOwnerCommentPayload payload) => new(
        Repository: payload.Item.Repository.ToString(), Number: payload.Item.Number.Value, Text: payload.Text);

    public PostOwnerCommentPayload ToPayload()
    {
        var item = new RepositoryItemId(RepositoryId.Parse(Repository), new IssueNumber(Number));

        return new PostOwnerCommentPayload(item, Text);
    }
}
