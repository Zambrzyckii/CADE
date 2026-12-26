using Cade.Application.Outbox.PullRequests;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using static Cade.Adapters.Postgres.Outbox.Payloads.OutboxPayloadCodec;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal sealed record PullRequestDto(
    string Repository, string Head, string Base, string Title, string Body, bool UpdateOnly = false, int? Number = null)
{
    public static PullRequestDto From(OpenPullRequestPayload payload) => From(payload.Draft, updateOnly: false, number: null);

    public static PullRequestDto From(UpdatePullRequestPayload payload) =>
        From(payload.Draft, updateOnly: true, number: payload.Number);

    public object ToPayload(string key)
    {
        var draft = new PullRequestDraft(
            RepositoryId.Parse(Repository), AgentBranch.Parse(Head), BranchName.Parse(Base), TaskTitle.Parse(Title), Body);
        return (UpdateOnly, Number) switch
        {
            (false, _) => new OpenPullRequestPayload(draft),
            (true, { } number) => new UpdatePullRequestPayload(draft, number),
            _ => throw new StoredDataException(
                table: Table, key: key, reason: "its payload sets updateOnly but no number"),
        };
    }

    private static PullRequestDto From(PullRequestDraft draft, bool updateOnly, int? number) => new(
        Repository: draft.Repository.ToString(),
        Head: draft.Head.Value,
        Base: draft.Base.Value,
        Title: draft.Title.Value,
        Body: draft.Body,
        UpdateOnly: updateOnly,
        Number: number);
}
