using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Panel;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Npgsql;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Tasks;

internal static class TaskRowSql
{
    internal const string TaskSelect =
        """
        select t.id, t.slug, t.repo, t.title, i.number as issue, t.kind, t.status, t.status_reason, t.merge_state,
            t.attempt, t.pull_request_number, t.state_since, t.created_at,
            coalesce(t.lease_expires_at > now(), false) as has_live_lease,
            exists (select 1 from decisions d where d.task_id = t.id and d.action = @approveSplit and d.decision is null)
                as has_open_split,
            totals.runs, totals.cost_usd, newest.id as newest_run_id, newest.kind as newest_run_kind,
            newest.passed as newest_run_passed, newest.decision as newest_run_decision
        from tasks t
        left join issues i on i.task_id = t.id
        cross join lateral (
            select count(*)::int as runs, coalesce(sum(r.total_cost_usd), 0) as cost_usd
            from runs r where r.task_id = t.id) totals
        left join lateral (
            select r.id, r.kind, r.result->'verification'->>'passed' as passed, r.result->'verdict'->>'decision' as decision
            from runs r where r.task_id = t.id
            order by r.started_at desc, r.id desc
            limit 1) newest on true
        """;

    internal static Task<IEnumerable<TaskSelectRow>> ListAsync(NpgsqlConnection connection, int take, CancellationToken ct) =>
        connection.QueryAsync<TaskSelectRow>(
            TaskSelect + " where t.id in (select id from tasks order by state_since desc, id desc limit @take)"
                + " order by t.state_since desc, t.id desc",
            new { take, approveSplit = DecisionNames.ApproveSplitAction },
            transaction: null,
            ct);

    internal static Task<IEnumerable<TaskSelectRow>> AmongAsync(
        NpgsqlConnection connection, long[] tasks, CancellationToken ct) =>
        connection.QueryAsync<TaskSelectRow>(
            TaskSelect + " where t.id = any(@tasks) order by t.state_since desc, t.id desc",
            new { tasks, approveSplit = DecisionNames.ApproveSplitAction },
            transaction: null,
            ct);

    internal static Task<TaskSelectRow?> FindAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, TaskKey task, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<TaskSelectRow>(
            TaskSelect + " where t.id = @taskId",
            new { taskId = task, approveSplit = DecisionNames.ApproveSplitAction },
            snapshot,
            ct);

    internal static Task<string> SpecAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, TaskKey task, CancellationToken ct) =>
        connection.QuerySingleAsync<string>(
            """select spec from tasks where id = @taskId""", new { taskId = task }, snapshot, ct);

    internal static async Task<string?> PullRequestTextAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, TaskKey task, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<PullRequestTextRow>(
            """
            select idempotency_key, payload::text as payload
            from outbox_actions
            where task_id = @taskId and type = @openPullRequest and status = @done
            order by updated_at desc, id desc
            limit 1
            """,
            new
            {
                taskId = task,
                openPullRequest = OutboxActionTypeNames.Name(OutboxActionType.OpenPullRequest),
                done = OutboxStatusNames.Done,
            },
            snapshot,
            ct);

        return row is null ? null : BodyOf(row);
    }

    internal static TaskRow ToTask(TaskSelectRow row)
    {
        var link = TaskSql.StoredLink(key: row.Slug, number: row.PullRequestNumber, mergeState: row.MergeState);
        return new TaskRow(
            Key: new TaskKey(row.Id),
            Id: TaskSql.StoredSlug(row.Slug),
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            Title: row.Title,
            Issue: row.Issue is { } issue ? new IssueNumber(issue) : null,
            Kind: Word<TaskKind>(
                TaskKindNames.TryParse, table: TaskSql.TasksTable, key: row.Slug, column: "kind", value: row.Kind),
            State: TaskSql.StoredState(key: row.Slug, status: row.Status),
            StateReason: row.StatusReason,
            MergeState: link?.State,
            Attempt: row.Attempt,
            PullRequest: link?.Number,
            Runs: row.Runs,
            CostUsd: row.CostUsd,
            CreatedAt: TaskSql.ToUtc(row.CreatedAt),
            StateSince: TaskSql.ToUtc(row.StateSince),
            HasLiveLease: row.HasLiveLease,
            HasOpenSplit: row.HasOpenSplit,
            NewestRunKind: row.NewestRunKind is { } kind
                ? Word<RunKind>(
                    RunKindNames.TryParse, table: RunsTable, key: row.NewestRunId!, column: "kind", value: kind)
                : null,
            NewestRunFailedChecks: FailedChecks(row),
            NewestRunApproval: row.NewestRunDecision is { } decision
                ? Word<ReviewApproval>(
                    ReviewApprovalNames.TryParse, table: RunsTable, key: row.NewestRunId!,
                    column: "result.verdict.decision", value: decision)
                : null);
    }

    private static string BodyOf(PullRequestTextRow row)
    {
        var payload = OutboxPayloadCodec.Deserialize(row.IdempotencyKey, OutboxActionType.OpenPullRequest, row.Payload);
        return payload switch
        {
            OpenPullRequestPayload open => open.Draft.Body,
            UpdatePullRequestPayload update => update.Draft.Body,
            _ => throw new InvalidOperationException($"Unknown pull request payload {payload.GetType().Name}."),
        };
    }

    private static bool FailedChecks(TaskSelectRow row)
    {
        if (row.NewestRunPassed is not { } passed)
        {
            return false;
        }

        return !Word<bool>(
            bool.TryParse, table: RunsTable, key: row.NewestRunId!, column: "result.verification.passed", value: passed);
    }
}
