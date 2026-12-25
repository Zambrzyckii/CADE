using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Telemetry;
using Cade.Domain.Findings;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Npgsql;

namespace Cade.Adapters.Postgres.Outbox;

internal sealed class PostgresOutboxStore(NpgsqlDataSource db) : IOutboxStore
{
    private const string Table = "outbox_actions";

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
        return rows.ToDictionary(row => row.IdempotencyKey, row => ReadResult(row.IdempotencyKey, row.Result));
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

    /// <summary>
    /// The finally block disposes the connection and the transaction only when no claim was built.
    /// A <see cref="PostgresOutboxClaim"/> owns both from its construction.
    /// </summary>
    private async Task<ClaimAttempt> TryClaimAsync(CancellationToken ct)
    {
        var connection = await db.OpenAsync(ct);
        var transaction = await connection.BeginTransactionAsync(ct);
        PostgresOutboxClaim? claim = null;
        try
        {
            if (await LockNextRowAsync(connection, transaction, ct) is not { } row)
            {
                return new ClaimAttempt.NothingLeft();
            }

            if (await ReadPayloadOrFailAsync(connection, transaction, row, ct) is not { } action)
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

    private static async Task<ActionRow?> LockNextRowAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct)
    {
        return await connection.QuerySingleOrDefaultAsync<ActionRow>(
            """
            select id, task_id, attempt, issue_id, finding_id, seq, type, idempotency_key, payload::text as payload,
                   attempts, max_attempts, traceparent
            from outbox_actions a
            where a.status = @pending and a.available_at <= now()
              and not exists (select 1 from outbox_actions b
                              where (b.task_id = a.task_id or b.issue_id = a.issue_id or b.finding_id = a.finding_id)
                                and b.seq < a.seq and b.status = @pending)
            order by a.id
            limit 1
            for update skip locked
            """,
            new { pending = OutboxStatusNames.Pending },
            transaction,
            ct);
    }

    /// <summary>
    /// Fails a payload that does not read for good, in the transaction that read it.
    /// Otherwise its row would roll back on every poll and block its task with no signal.
    /// The type is read outside the catch, because outbox_actions_type_check keeps every stored type known.
    /// </summary>
    private static async Task<OutboxAction?> ReadPayloadOrFailAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, ActionRow row, CancellationToken ct)
    {
        var type = StoredType(row.IdempotencyKey, row.Type);
        TaskKey? task = row.TaskId is { } id ? new TaskKey(id) : null;
        object payload;
        try
        {
            payload = OutboxPayloadCodec.Deserialize(row.IdempotencyKey, type, row.Payload);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            var failure = new OutboxFailure(
                Id: row.Id, IdempotencyKey: row.IdempotencyKey, Task: task, Attempt: row.Attempt, Type: type,
                Error: $"could not read the payload: {error.Message}");
            await PostgresOutboxClaim.FailForGoodAsync(connection, transaction, failure, ct);
            return null;
        }

        return new OutboxAction(
            Id: row.Id,
            TaskKey: task,
            Attempt: row.Attempt,
            Seq: row.Seq,
            Type: type,
            IdempotencyKey: row.IdempotencyKey,
            Payload: payload,
            Tries: row.Attempts,
            MaxTries: row.MaxAttempts,
            IssueKey: row.IssueId is { } issue ? new IssueKey(issue) : null,
            FindingKey: row.FindingId is { } finding ? new FindingKey(finding) : null,
            TraceParent: row.TraceParent);
    }

    /// <summary>
    /// A result with none of the fields that <see cref="PostgresOutboxClaim"/> writes is an <see cref="OutboxResult.Done"/>.
    /// </summary>
    private static OutboxResult ReadResult(string key, string? json)
    {
        var dto = json is null
            ? null
            : Json.Read<ResultDto>(json: json, options: Json.Database, table: Table, key: key, what: "result");
        return dto switch
        {
            { Issue: { } issue } => new OutboxResult.IssueCreated(new IssueNumber(issue)),
            { CommentId: { } comment } => new OutboxResult.CommentPosted(comment),
            { PullRequest: { } pullRequest } => new OutboxResult.PullRequestOpened(
                new PullRequestRef(pullRequest.Number, new Uri(pullRequest.Url))),
            _ => new OutboxResult.Done(),
        };
    }

    private static OutboxActionType StoredType(string key, string type) =>
        OutboxActionTypeNames.TryParse(type, out var parsed)
            ? parsed
            : throw TaskSql.Unknown(table: "outbox_actions", key: key, column: "type", value: type);

    private sealed class ResultRow
    {
        public string IdempotencyKey { get; set; } = "";

        public string? Result { get; set; }
    }

    private sealed record ResultDto(int? Issue, long? CommentId, PullRequestResultDto? PullRequest);

    private sealed record PullRequestResultDto(int Number, string Url);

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

        public long? FindingId { get; set; }

        public int Seq { get; set; }

        public string Type { get; set; } = "";

        public string IdempotencyKey { get; set; } = "";

        public string Payload { get; set; } = "";

        public int Attempts { get; set; }

        public int MaxAttempts { get; set; }

        public string? TraceParent { get; set; }
    }

    private abstract record ClaimAttempt
    {
        public sealed record Claimed(PostgresOutboxClaim Claim) : ClaimAttempt;

        public sealed record NothingLeft : ClaimAttempt;

        public sealed record TryAgain : ClaimAttempt;
    }
}
