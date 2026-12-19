using Cade.Adapters.Postgres.Queue;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Delivery;

internal sealed class PostgresDeliveryLedger(NpgsqlDataSource db) : IDeliveryLedger
{
    public async Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<OpenDeliveryRow>(
            """
            select id, slug, repo, pull_request_number, pushed_sha, status, attempt, state_since
            from tasks
            where merge_state = @open
            order by id
            """,
            new { open = PullRequestStateNames.Name(PullRequestState.Open) },
            transaction: null,
            ct);
        return [.. rows.Select(row => new OpenDelivery(
            TaskKey: new TaskKey(row.Id),
            Task: TaskSql.StoredSlug(row.Slug),
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            PullRequestNumber: new PullRequestNumber(row.PullRequestNumber),
            PushedCommit: TaskSql.Stored(key: row.Slug, column: "pushed_sha", parse: () => RequiredCommit(row.PushedSha)),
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

        if (await SetMergeStateAsync(connection, transaction, task, state, ct) is not { } attempt)
        {
            return;
        }

        await DecideAsync(connection, transaction, task, state, ct);
        await TaskSql.InsertActionsAsync(connection, transaction, task, attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Queued, TaskState.NeedsHuman);
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<BlockedRow>(
            """
            update tasks t
            set status = @needsHuman, status_reason = 'dependency ' || b.slug || ' was closed without merge',
                state_since = now(), updated_at = now()
            from (
                select distinct on (d.task_id) d.task_id, p.slug
                from task_dependencies d join tasks p on p.id = d.depends_on_id
                where p.merge_state = @closed
                order by d.task_id, p.id) b
            where t.id = b.task_id and t.status = @queued
            returning t.slug as task_slug, b.slug as dependency_slug
            """,
            new
            {
                closed = PullRequestStateNames.Name(PullRequestState.Closed),
                needsHuman = TaskStateNames.Name(TaskState.NeedsHuman),
                queued = TaskStateNames.Name(TaskState.Queued),
            },
            transaction: null,
            ct);
        return [.. rows.Select(row => new BlockedTask(
            Id: TaskSql.StoredSlug(row.TaskSlug), Dependency: TaskSql.StoredSlug(row.DependencySlug)))];
    }

    public async Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var state = await connection.QuerySingleOrDefaultAsync<string>(
            """select merge_state from tasks where id = @taskId""", new { taskId = task }, transaction: null, ct);
        return state is null ? null : TaskSql.StoredMergeState(key: TaskSql.KeyOf(task.Value), mergeState: state);
    }

    // No check constraint ties pushed_sha to merge_state, so an open row can lack it. The refusal is an
    // InvalidInputException because TaskSql.Stored turns only that type into the StoredDataException that names the column.
    private static CommitId RequiredCommit(string? sha) =>
        sha is null ? throw new InvalidInputException("Commit id is missing.") : CommitId.Parse(sha);

    private static async Task<int?> SetMergeStateAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, PullRequestSnapshot state, CancellationToken ct)
    {
        return await connection.QuerySingleOrDefaultAsync<int?>(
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
            ct);
    }

    // The merge decision is one SQL case because it compares the reviewed_sha of each open decision with the head inside
    // the database. Deciding in C# would need a read of those decisions first.
    private static async Task DecideAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, PullRequestSnapshot state, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update decisions d
            set decided_at = now(),
                decision = case
                    when @pullRequestClosed then @closed
                    when d.reviewed_sha = @head then @mergedAsIs
                    else @mergedAfterChanges
                end
            where d.task_id = @taskId and d.action = @mergeAction and d.decision is null
            """,
            new
            {
                taskId = task,
                pullRequestClosed = state.State == PullRequestState.Closed,
                head = state.HeadCommit.Value,
                closed = DecisionNames.Closed,
                mergedAsIs = DecisionNames.MergedAsIs,
                mergedAfterChanges = DecisionNames.MergedAfterChanges,
                mergeAction = DecisionNames.MergeAction,
            },
            transaction,
            ct);
    }

    private sealed class OpenDeliveryRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public int PullRequestNumber { get; set; }

        public string? PushedSha { get; set; }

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
