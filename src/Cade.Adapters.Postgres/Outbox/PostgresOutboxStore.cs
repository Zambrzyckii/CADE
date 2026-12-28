using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Outbox.Claiming;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Outbox.Results;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Tasks;
using Cade.Application.Telemetry;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;
using Npgsql;

namespace Cade.Adapters.Postgres.Outbox;

internal sealed class PostgresOutboxStore(NpgsqlDataSource db) : IOutboxStore
{
    private static readonly string[] InUseNames =
        [TaskStateNames.Name(TaskState.Delivering), TaskStateNames.Name(TaskState.NeedsHuman)];

    public async Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct)
    {
        while (true)
        {
            var attempt = await TryClaimAsync(ct);
            switch (attempt)
            {
                case ClaimAttempt.Claimed claimed:
                    return claimed.Claim;
                case ClaimAttempt.NothingLeft:
                    return null;
                case ClaimAttempt.TryAgain:
                    continue;
                default:
                    throw new InvalidOperationException($"Unknown claim attempt {attempt.GetType().Name}.");
            }
        }
    }

    public async Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(
        IReadOnlyList<string> keys, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<ResultRow>(
            """
            select idempotency_key, result::text as result from outbox_actions
            where idempotency_key = any(@keys) and status = @done
            """,
            new { keys = keys.ToArray(), done = OutboxStatusNames.Done },
            transaction: null,
            ct);
        return rows.ToDictionary(row => row.IdempotencyKey, row => OutboxResultCodec.ReadResult(row.IdempotencyKey, row.Result));
    }

    public async Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var locations = await connection.QueryAsync<string>(
            """
            select distinct a.payload ->> 'workspace'
            from outbox_actions a join tasks t on t.id = a.task_id
            where a.type = @pushBranch and t.status = any(@inUse)
              and a.payload ->> 'workspace' is not null
            """,
            new { pushBranch = OutboxActionTypeNames.Name(OutboxActionType.PushBranch), inUse = InUseNames },
            transaction: null,
            ct);
        return [.. locations.Select(WorkspaceLocation.Parse)];
    }

    public async Task<int> EnqueueForIssueAsync(IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        var keys = actions
            .Select(action => OutboxKeys.ForIssue(issue, action.Type, action.Purpose))
            .ToList();
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await connection.ExecuteAsync(
            """select id from issues where id = @issueId for update""",
            new { issueId = issue },
            transaction,
            ct);

        var inserted = 0;
        for (var i = 0; i < actions.Count; i++)
        {
            inserted += await connection.ExecuteAsync(
                """
                insert into outbox_actions (issue_id, seq, type, idempotency_key, payload, traceparent)
                select @issueId, coalesce(max(seq), 0) + 1, @type, @key, @payload::jsonb, @traceParent
                from outbox_actions where issue_id = @issueId
                on conflict (idempotency_key) do nothing
                """,
                new
                {
                    issueId = issue,
                    type = OutboxActionTypeNames.Name(actions[i].Type),
                    key = keys[i],
                    payload = OutboxPayloadCodec.Serialize(actions[i].Payload),
                    traceParent = Spans.CurrentTraceParent,
                },
                transaction,
                ct);
        }

        await transaction.CommitAsync(ct);
        return inserted;
    }

    public async Task<ItemWriteResult> EnqueueForItemAsync(
        RepositoryItemId item, PurposedOutboxAction action, CancellationToken ct)
    {
        var key = OutboxKeys.ForItem(item, action.Type, action.Purpose);
        var payload = OutboxPayloadCodec.Serialize(action.Payload);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var same = await ItemOutboxSql.FindSamePayloadAsync(
            connection: connection, transaction: transaction, key: key, payload: payload, ct: ct);
        if (same is { } unchanged)
        {
            return unchanged ? new ItemWriteResult.Written(0) : new ItemWriteResult.OtherPayload();
        }

        if (!await ItemOutboxSql.LockOpenItemAsync(connection, transaction, item, ct))
        {
            return new ItemWriteResult.ItemNotOpen();
        }

        if (await ItemOutboxSql.HasOtherPendingAsync(connection, transaction, item, key, ct))
        {
            return new ItemWriteResult.ActionWaiting();
        }

        var inserted = await ItemOutboxSql.InsertAsync(
            connection: connection, transaction: transaction, item: item, type: action.Type, key: key, payload: payload, ct: ct);

        await transaction.CommitAsync(ct);
        return new ItemWriteResult.Written(inserted);
    }

    public async Task<OutboxWriteResult> EnqueueForTaskAsync(
        TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        var keys = actions
            .Select(action => OutboxKeys.For(task, attempt, action.Type, action.Purpose))
            .ToList();
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var current = await connection.QuerySingleOrDefaultAsync<TaskLockRow>(
            """select attempt, status from tasks where id = @taskId for update""",
            new { taskId = task },
            transaction,
            ct);
        if (current is null)
        {
            throw new InvalidOperationException($"Task {task} does not exist, so no outbox action can be written for it.");
        }

        if (current.Attempt != attempt || current.Status != TaskStateNames.Name(expected))
        {
            return new OutboxWriteResult.TaskMovedOn(TaskSql.StoredState(key: task.ToString(), status: current.Status));
        }

        var inserted = 0;
        for (var i = 0; i < actions.Count; i++)
        {
            inserted += await connection.ExecuteAsync(
                """
                insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload, traceparent)
                select @taskId, @attempt, coalesce(max(seq), 0) + 1, @type, @key, @payload::jsonb, @traceParent
                from outbox_actions where task_id = @taskId
                on conflict (idempotency_key) do nothing
                """,
                new
                {
                    taskId = task,
                    attempt,
                    type = OutboxActionTypeNames.Name(actions[i].Type),
                    key = keys[i],
                    payload = OutboxPayloadCodec.Serialize(actions[i].Payload),
                    traceParent = Spans.CurrentTraceParent,
                },
                transaction,
                ct);
        }

        await transaction.CommitAsync(ct);
        return new OutboxWriteResult.Written(inserted);
    }

    // A PostgresOutboxClaim owns the connection and the transaction from its construction.
    private async Task<ClaimAttempt> TryClaimAsync(CancellationToken ct)
    {
        var connection = await db.OpenAsync(ct);
        var transaction = await connection.BeginTransactionAsync(ct);
        PostgresOutboxClaim? claim = null;
        try
        {
            if (await OutboxClaimSql.LockNextRowAsync(connection, transaction, ct) is not { } row)
            {
                return new ClaimAttempt.NothingLeft();
            }

            if (await OutboxClaimSql.ReadPayloadOrFailAsync(connection, transaction, row, ct) is not { } action)
            {
                await transaction.CommitAsync(ct);
                return new ClaimAttempt.TryAgain();
            }

            claim = new PostgresOutboxClaim(connection, transaction, action);
            return new ClaimAttempt.Claimed(claim);
        }
        finally
        {
            if (claim is null)
            {
                await transaction.DisposeAsync();
                await connection.DisposeAsync();
            }
        }
    }
}
