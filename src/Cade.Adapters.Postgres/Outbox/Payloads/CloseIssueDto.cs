using Cade.Application.Outbox.Issues;
using Cade.Domain.Repositories;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal sealed record CloseIssueDto(string Repository, int Number, string Comment)
{
    public static CloseIssueDto From(CloseIssuePayload payload) => new(
        Repository: payload.Repository.ToString(), Number: payload.Number.Value, Comment: payload.Comment);

    public CloseIssuePayload ToPayload() => new(
        Repository: RepositoryId.Parse(Repository), Number: new IssueNumber(Number), Comment: Comment);
}
