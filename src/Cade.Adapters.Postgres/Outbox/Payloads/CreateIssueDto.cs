using Cade.Application.Outbox;
using Cade.Application.Outbox.Issues;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using static Cade.Adapters.Postgres.Outbox.Payloads.OutboxPayloadCodec;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal sealed record CreateIssueDto(
    string Repository, string Title, string Goal, string AcceptanceCriteria, string Kind, string? Area, string? OutOfScope,
    int? Parent, string[] DependsOnKeys, string Label, long? ApprovedByCommentId, long? ReplacesTask,
    long? Finding = null)
{
    public static CreateIssueDto From(CreateIssuePayload payload) => new(
        Repository: payload.Repository.ToString(),
        Title: payload.Body.Title.Value,
        Goal: payload.Body.Goal,
        AcceptanceCriteria: payload.Body.AcceptanceCriteria,
        Kind: TaskKindNames.Name(payload.Body.Kind),
        Area: payload.Body.Area,
        OutOfScope: payload.Body.OutOfScope,
        Parent: payload.Parent?.Value,
        DependsOnKeys: [.. payload.DependsOnKeys],
        Label: payload.Label.LabelName,
        ApprovedByCommentId: payload.ApprovedByCommentId,
        ReplacesTask: payload.ReplacesTask?.Value,
        Finding: payload.Finding?.Value);

    public CreateIssuePayload ToPayload(string key) => new(
        Repository: RepositoryId.Parse(Repository),
        Body: new IssueBody(
            Title: TaskTitle.Parse(Title),
            Goal: Goal,
            AcceptanceCriteria: AcceptanceCriteria,
            Kind: TaskKindNames.TryParse(Kind, out var kind)
                ? kind
                : throw new StoredDataException(table: Table, key: key, reason: $"its payload kind '{Kind}' is unknown"),
            Area: Area,
            OutOfScope: OutOfScope),
        Parent: Parent is { } parent ? new IssueNumber(parent) : null,
        DependsOnKeys: DependsOnKeys,
        Label: LabelKindOf(key),
        ApprovedByCommentId: ApprovedByCommentId,
        ReplacesTask: ReplacesTask is { } task ? new TaskKey(task) : null,
        Finding: Finding is { } finding ? new FindingKey(finding) : null);

    private IssueLabelKind LabelKindOf(string key)
    {
        foreach (var kind in Enum.GetValues<IssueLabelKind>())
        {
            if (kind.LabelName == Label)
            {
                return kind;
            }
        }

        throw new StoredDataException(table: Table, key: key, reason: $"its payload label '{Label}' is unknown");
    }
}
