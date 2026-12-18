using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;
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
            var connection = await db.OpenAsync(ct);
            var transaction = await connection.BeginTransactionAsync(ct);
            var handedOver = false;
            try
            {
                var row = await connection.QuerySingleOrDefaultAsync<ActionRow>(
                    """
                    select id, task_id, attempt, issue_id, seq, type, idempotency_key, payload::text as payload, attempts, max_attempts
                    from outbox_actions a
                    where a.status = @pending and a.available_at <= now()
                      and not exists (select 1 from outbox_actions b
                                      where (b.task_id = a.task_id or b.issue_id = a.issue_id)
                                        and b.seq < a.seq and b.status = @pending)
                    order by a.id
                    limit 1
                    for update skip locked
                    """,
                    new { pending = OutboxStatusNames.Pending },
                    transaction,
                    ct);
                if (row is null)
                {
                    return null;
                }

                var type = StoredType(row.IdempotencyKey, row.Type);
                object payload;
                try
                {
                    payload = OutboxPayloadCodec.Deserialize(row.IdempotencyKey, type, row.Payload);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    await PostgresOutboxClaim.WriteFailureAsync(
                        connection, transaction, row.Id, row.TaskId, row.Attempt, type,
                        $"could not read the payload: {error.Message}", null, ct);
                    await transaction.CommitAsync(ct);
                    continue;
                }

                var action = new OutboxAction(
                    Id: row.Id,
                    TaskKey: row.TaskId is { } task ? new TaskKey(task) : null,
                    Attempt: row.Attempt,
                    Seq: row.Seq,
                    Type: type,
                    IdempotencyKey: row.IdempotencyKey,
                    Payload: payload,
                    Tries: row.Attempts,
                    MaxTries: row.MaxAttempts,
                    IssueKey: row.IssueId is { } issue ? new IssueKey(issue) : null);
                handedOver = true;
                return new PostgresOutboxClaim(connection, transaction, action);
            }
            finally
            {
                if (!handedOver)
                {
                    await transaction.DisposeAsync();
                    await connection.DisposeAsync();
                }
            }
        }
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
                insert into outbox_actions (issue_id, seq, type, idempotency_key, payload)
                select @issueId, coalesce(max(seq), 0) + 1, @type, @key, @payload::jsonb
                from outbox_actions where issue_id = @issueId
                on conflict (idempotency_key) do nothing
                """,
                new
                {
                    issueId = issue,
                    type = OutboxActionTypeNames.Name(actions[i].Type),
                    key = keys[i],
                    payload = OutboxPayloadCodec.Serialize(actions[i].Payload),
                },
                transaction,
                ct);
        }

        await transaction.CommitAsync(ct);
        return inserted;
    }

    public async Task<OutboxWriteResult> EnqueueForTaskAsync(
        TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        var keys = actions
            .Select(action => OutboxKeys.For(task, attempt, action.Type, action.Purpose))
            .ToList();
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var current = await connection.QuerySingleOrDefaultAsync<TaskRow>(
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
            return new OutboxWriteResult.TaskMovedOn(StoredState(task, current.Status));
        }

        var inserted = 0;
        for (var i = 0; i < actions.Count; i++)
        {
            inserted += await connection.ExecuteAsync(
                """
                insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload)
                select @taskId, @attempt, coalesce(max(seq), 0) + 1, @type, @key, @payload::jsonb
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
                },
                transaction,
                ct);
        }

        await transaction.CommitAsync(ct);
        return new OutboxWriteResult.Written(inserted);
    }

    private static OutboxActionType StoredType(string key, string type) =>
        OutboxActionTypeNames.TryParse(type, out var parsed)
            ? parsed
            : throw new StoredDataException(table: "outbox_actions", key: key, reason: $"its type '{type}' is unknown");

    private static TaskState StoredState(TaskKey task, string status) =>
        TaskStateNames.TryParse(status, out var state)
            ? state
            : throw new StoredDataException(table: "tasks", key: task.ToString(), reason: $"its status '{status}' is unknown");

    private sealed class TaskRow
    {
        public int Attempt { get; set; }

        public string Status { get; set; } = "";
    }

    private sealed class ActionRow
    {
        public long Id { get; set; }

        public long? TaskId { get; set; }

        public int? Attempt { get; set; }

        public long? IssueId { get; set; }

        public int Seq { get; set; }

        public string Type { get; set; } = "";

        public string IdempotencyKey { get; set; } = "";

        public string Payload { get; set; } = "";

        public int Attempts { get; set; }

        public int MaxAttempts { get; set; }
    }
}
