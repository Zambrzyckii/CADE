using Cade.Adapters.Postgres.Queue;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres.Delivery;

internal sealed class PostgresDeliveryLedger(NpgsqlDataSource db) : IDeliveryLedger
{
    private const string DecisionMergedAsIs = "merged_as_is";
    private const string DecisionMergedAfterChanges = "merged_after_changes";
    private const string DecisionClosed = "closed";

    public async Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<OpenDeliveryRow>(new CommandDefinition(
            """
            select id, slug, repo, pull_request_number, pushed_sha, status, attempt, state_since
            from tasks
            where merge_state = @open
            order by id
            """,
            new { open = PullRequestStateNames.Name(PullRequestState.Open) },
            cancellationToken: ct));
        return [.. rows.Select(row => new OpenDelivery(
            TaskKey: new TaskKey(row.Id),
            Task: TaskSql.StoredSlug(row.Slug),
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            PullRequestNumber: new PullRequestNumber(row.PullRequestNumber),
            PushedCommit: TaskSql.Stored(key: row.Slug, column: "pushed_sha", parse: () => CommitId.Parse(row.PushedSha)),
            State: TaskSql.StoredState(key: row.Slug, status: row.Status),
            Attempt: row.Attempt,
            StateSince: TaskSql.ToUtc(row.StateSince)))];
    }

    public async Task RecordPullRequestStateAsync(
        TaskKey task, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        if (state.State == PullRequestState.Open)
        {
            return;
        }

        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var attempt = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(
            """
            update tasks
            set merge_state = @state, merged_sha = @mergedSha, merge_changed_at = coalesce(@changedAt, now()), updated_at = now()
            where id = @taskId and merge_state = @open
            returning attempt
            """,
            new
            {
                taskId = task,
                state = PullRequestStateNames.Name(state.State),
                open = PullRequestStateNames.Name(PullRequestState.Open),
                mergedSha = state.State == PullRequestState.Merged ? state.HeadCommit.Value : null,
                changedAt = state.ChangedAt?.ToUniversalTime(),
            },
            transaction,
            cancellationToken: ct));
        if (attempt is null)
        {
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            update decisions d
            set decided_at = now(),
                decision = case
                    when @pullRequestClosed then @closed
                    when d.reviewed_sha = @head then @mergedAsIs
                    else @mergedAfterChanges
                end
            where d.task_id = @taskId and d.action = 'merge' and d.decision is null
            """,
            new
            {
                taskId = task,
                pullRequestClosed = state.State == PullRequestState.Closed,
                head = state.HeadCommit.Value,
                closed = DecisionClosed,
                mergedAsIs = DecisionMergedAsIs,
                mergedAfterChanges = DecisionMergedAfterChanges,
            },
            transaction,
            cancellationToken: ct));
        await TaskSql.InsertActionsAsync(connection, transaction, task, attempt.Value, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Queued, TaskState.NeedsHuman);
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<BlockedRow>(new CommandDefinition(
            """
            update tasks t
            set status = 'needs_human', status_reason = 'dependency ' || b.slug || ' was closed without merge',
                state_since = now(), updated_at = now()
            from (
                select distinct on (d.task_id) d.task_id, p.slug
                from task_dependencies d join tasks p on p.id = d.depends_on_id
                where p.merge_state = @closed
                order by d.task_id, p.id) b
            where t.id = b.task_id and t.status = 'queued'
            returning t.slug as task_slug, b.slug as dependency_slug
            """,
            new { closed = PullRequestStateNames.Name(PullRequestState.Closed) },
            cancellationToken: ct));
        return [.. rows.Select(row => new BlockedTask(
            Id: TaskSql.StoredSlug(row.TaskSlug), Dependency: TaskSql.StoredSlug(row.DependencySlug)))];
    }

    public async Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var state = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            """select merge_state from tasks where id = @taskId""", new { taskId = task }, cancellationToken: ct));
        return state is null ? null : TaskSql.StoredMergeState(key: TaskSql.KeyOf(task.Value), mergeState: state);
    }

    private sealed class OpenDeliveryRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public int PullRequestNumber { get; set; }

        public string PushedSha { get; set; } = "";

        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public DateTime StateSince { get; set; }
    }

    private sealed class BlockedRow
    {
        public string TaskSlug { get; set; } = "";

        public string DependencySlug { get; set; } = "";
    }
}
