using Cade.Application.Outbox.PullRequests;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Adapters.Postgres.Outbox.Payloads.Items;

internal sealed record MergePullRequestDto(string Repository, int Number, string Head, string BaseBranch)
{
    public static MergePullRequestDto From(MergePullRequestPayload payload) => new(
        Repository: payload.Item.Repository.ToString(),
        Number: payload.Item.Number.Value,
        Head: payload.Head.Value,
        BaseBranch: payload.BaseBranch);

    public MergePullRequestPayload ToPayload()
    {
        var item = new RepositoryItemId(RepositoryId.Parse(Repository), new IssueNumber(Number));

        return new MergePullRequestPayload(item, CommitId.Parse(Head), BaseBranch);
    }
}
