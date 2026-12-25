using System.Globalization;
using Cade.Adapters.Postgres.Outbox;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Telemetry;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Queue;

internal static class TaskSql
{
    public const int RetryGrant = 3;
    public const string TasksTable = "tasks";

    public static string LowercaseRepository(RepositoryId repository) => repository.ToString().ToLowerInvariant();

    /// <summary>Names a row in an error when only its id is in hand. Every other row is named by its slug.</summary>
    public static string KeyOf(long taskId) => taskId.ToString(CultureInfo.InvariantCulture);

    public static TaskState StoredState(string key, string status) =>
        TaskStateNames.TryParse(status, out var state)
            ? state
            : throw Unknown(table: TasksTable, key: key, column: "status", value: status);

    public static PullRequestState StoredMergeState(string key, string mergeState) =>
        PullRequestStateNames.TryParse(mergeState, out var state)
            ? state
            : throw Unknown(table: TasksTable, key: key, column: "merge_state", value: mergeState);

    /// <summary>Throws for a row with only one of number and merge state, which the outbox writes in one statement.</summary>
    public static PullRequestLink? StoredLink(string key, int? number, string? mergeState) => (number, mergeState) switch
    {
        (null, null) => null,
        ({ } known, { } state) =>
            new PullRequestLink(new PullRequestNumber(known), StoredMergeState(key: key, mergeState: state)),
        ({ } known, null) => throw new StoredDataException(
            table: TasksTable, key: key, reason: $"its pull_request_number {known} has no merge_state"),
        (null, { } state) => throw new StoredDataException(
            table: TasksTable, key: key, reason: $"its merge_state '{state}' has no pull_request_number"),
    };

    public static TaskId StoredSlug(string slug) => Stored(key: slug, column: "slug", parse: () => TaskId.Parse(slug));

    public static T Stored<T>(string key, string column, Func<T> parse)
    {
        try
        {
            return parse();
        }
        catch (InvalidInputException exception)
        {
            throw new StoredDataException(
                table: TasksTable, key: key, reason: $"its {column} is invalid: {exception.Message.TrimEnd('.')}",
                innerException: exception);
        }
    }

    public static StoredDataException Unknown(string table, string key, string column, string value) =>
        new(table: table, key: key, reason: $"its {column} '{value}' is unknown");

    public static DateTimeOffset ToUtc(DateTime stateSince) => new(DateTime.SpecifyKind(stateSince, DateTimeKind.Utc));

    public static async Task InsertActionsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, int attempt,
        IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        foreach (var action in actions)
        {
            await connection.ExecuteAsync(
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
                    type = OutboxActionTypeNames.Name(action.Type),
                    key = OutboxKeys.For(task, attempt, action.Type, action.Purpose),
                    payload = OutboxPayloadCodec.Serialize(action.Payload),
                    traceParent = Spans.CurrentTraceParent,
                },
                transaction,
                ct);
        }
    }

    /// <summary>
    /// Call only while holding the lock on the findings row.
    /// A key that exists already fails the insert, because a finding that was filed before must not be filed again.
    /// </summary>
    public static async Task InsertFindingActionAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, FindingKey finding, PurposedOutboxAction action,
        CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            insert into outbox_actions (finding_id, seq, type, idempotency_key, payload, traceparent)
            select @findingId, coalesce(max(seq), 0) + 1, @type, @key, @payload::jsonb, @traceParent
            from outbox_actions where finding_id = @findingId
            """,
            new
            {
                findingId = finding.Value,
                type = OutboxActionTypeNames.Name(action.Type),
                key = OutboxKeys.ForFinding(finding, action.Type, action.Purpose),
                payload = OutboxPayloadCodec.Serialize(action.Payload),
                traceParent = Spans.CurrentTraceParent,
            },
            transaction,
            ct);
    }
}
