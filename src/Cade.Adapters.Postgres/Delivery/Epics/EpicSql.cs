using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Delivery.Epics;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Domain.Errors;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Delivery.Epics;

internal static class EpicSql
{
    private const string DecisionsTable = "decisions";

    private static readonly string[] UnopenedNames = [OutboxStatusNames.Failed, OutboxStatusNames.Skipped];

    internal static async Task<IReadOnlyList<EpicStatus>> ReadAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var epics = (await connection.QueryAsync<EpicRow>(
            """
            select t.id, t.slug, t.repo, t.attempt, i.number as issue, d.proposal_run_id, d.payload::text as payload
            from tasks t
            join issues i on i.task_id = t.id
            join decisions d on d.task_id = t.id and d.action = @approveSplit and d.decision = @approved
            where t.kind = @epic and t.status = @closedState
              and not exists (select 1 from outbox_actions a where a.task_id = t.id and a.type = @closeIssue)
            order by t.id
            """,
            new
            {
                approveSplit = DecisionNames.ApproveSplitAction,
                approved = DecisionNames.Approved,
                epic = TaskKindNames.Name(TaskKind.Epic),
                closedState = TaskStateNames.Name(TaskState.Closed),
                closeIssue = OutboxActionTypeNames.Name(OutboxActionType.CloseIssue),
            },
            transaction: null,
            ct)).ToList();
        if (epics.Count == 0)
        {
            return [];
        }

        var ids = epics.Select(epic => epic.Id).ToArray();
        var children = (await connection.QueryAsync<ChildRow>(
            """
            select t.parent_id, t.slug, i.number as issue, t.status, t.merge_state
            from tasks t join issues i on i.task_id = t.id
            where t.parent_id = any(@epics) and t.kind <> @epic
            order by t.id
            """,
            new { epics = ids, epic = TaskKindNames.Name(TaskKind.Epic) },
            transaction: null,
            ct)).ToLookup(row => row.ParentId);

        var unopenedKeys = (await connection.QueryAsync<string>(
            """
            select idempotency_key from outbox_actions
            where task_id = any(@epics) and type = @createIssue and status = any(@unopened)
            """,
            new
            {
                epics = ids,
                createIssue = OutboxActionTypeNames.Name(OutboxActionType.CreateIssue),
                unopened = UnopenedNames,
            },
            transaction: null,
            ct)).ToHashSet();

        return [.. epics.Select(row => ToEpic(row, unopenedKeys, children[row.Id]))];
    }

    private static EpicStatus ToEpic(EpicRow row, HashSet<string> unopenedKeys, IEnumerable<ChildRow> children)
    {
        var epic = new TaskKey(row.Id);
        var split = ApprovedSplit(row);
        return new EpicStatus(
            Epic: epic,
            Attempt: row.Attempt,
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            Issue: new IssueNumber(row.Issue),
            ExpectedChildren: split.Children.Count,
            UnopenedChildren:
            [
                .. split.Children
                    .Where((_, index) => unopenedKeys.Contains(
                        SplitIssues.KeyOf(epic: epic, attempt: row.Attempt, position: index + 1)))
                    .Select(child => child.Body.Title),
            ],
            Children: [.. children.Select(ToChild)]);
    }

    private static SplitProposal ApprovedSplit(EpicRow epic) =>
        epic is { ProposalRunId: { } run, Payload: { } payload }
            ? RunEvidenceCodec.ReadSplit(run: run, json: payload)
            : throw new StoredDataException(
                table: DecisionsTable, key: epic.Slug, reason: "its approved split names no plan run or has no payload");

    private static ChildStatus ToChild(ChildRow row) => new(
        Id: TaskSql.StoredSlug(row.Slug),
        Issue: new IssueNumber(row.Issue),
        State: TaskSql.StoredState(key: row.Slug, status: row.Status),
        MergeState: row.MergeState is { } mergeState
            ? TaskSql.StoredMergeState(key: row.Slug, mergeState: mergeState)
            : null);
}
