using Cade.Application.Outbox.Issues;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using static Cade.Adapters.Postgres.Outbox.Payloads.OutboxPayloadCodec;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal sealed record TargetDto(int? IssueNumber, string? PullRequestHead)
{
    public static TargetDto From(IssueTarget target) => new(target.IssueNumber, target.PullRequestHead?.Value);

    public IssueTarget ToIssueTarget(string key) => (IssueNumber, PullRequestHead) switch
    {
        ({ } number, null) => IssueTarget.Issue(number),
        (null, { } head) => IssueTarget.PullRequestFor(AgentBranch.Parse(head)),
        _ => throw new StoredDataException(
            table: Table, key: key, reason: "its payload target must name an issue number or a pull request head, not both"),
    };
}
