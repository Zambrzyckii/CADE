using System.Text.Json;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Outbox;

internal sealed class PostgresOutboxClaim(NpgsqlConnection connection, NpgsqlTransaction transaction, OutboxAction action) : IOutboxClaim
{
    private static readonly string DeliveringName = TaskStateNames.Name(TaskState.Delivering);

    public OutboxAction Action => action;

    public async Task<IReadOnlyList<PushBranchPayload>> CompleteAsync(OutboxResult result, CancellationToken ct)
    {
        PullRequestRef? pullRequest = (action.Payload, result) switch
        {
            (OpenPullRequestPayload or UpdatePullRequestPayload, OutboxResult.PullRequestOpened opened) => opened.PullRequest,
            (OpenPullRequestPayload or UpdatePullRequestPayload, _) =>
                throw new InvalidOperationException("An open_pull_request action must return the pull request."),
            _ => null,
        };
        long? commentId = result is OutboxResult.CommentPosted posted ? posted.CommentId : null;

        await connection.ExecuteAsync(
            """
            update outbox_actions
            set status = @done, attempts = attempts + 1, last_error = null, result = @result::jsonb, updated_at = now()
            where id = @id
            """,
            new { id = action.Id, result = ResultJson(pullRequest, commentId), done = OutboxStatusNames.Done },
            transaction,
            ct);

        IReadOnlyList<PushBranchPayload> pushes = [];
        if (action.TaskKey is { } task && action.Attempt is { } attempt)
        {
            pushes = await CompleteTaskPartAsync(task, attempt, pullRequest, ct);
        }

        await transaction.CommitAsync(ct);
        return pushes;
    }

    private async Task<IReadOnlyList<PushBranchPayload>> CompleteTaskPartAsync(
        TaskKey task, int attempt, PullRequestRef? pullRequest, CancellationToken ct)
    {
        if (action.Payload is PushBranchPayload push)
        {
            await connection.ExecuteAsync(
                """update tasks set pushed_sha = @commit, updated_at = now() where id = @taskId and attempt = @attempt""",
                new { commit = push.Commit.Value, taskId = task, attempt },
                transaction,
                ct);
        }

        if (pullRequest is not null && action.Payload is OpenPullRequestPayload)
        {
            await connection.ExecuteAsync(
                """
                update tasks
                set pull_request_number = @number, pull_request_url = @url, merge_state = @open, updated_at = now()
                where id = @taskId and attempt = @attempt
                """,
                new
                {
                    number = pullRequest.Number,
                    url = pullRequest.Url.AbsoluteUri,
                    taskId = task,
                    attempt,
                    open = PullRequestStateNames.Name(PullRequestState.Open),
                },
                transaction,
                ct);
        }

        var delivered = await connection.ExecuteAsync(
            """
            update tasks
            set status = @delivered, status_reason = null, lease_owner = null, lease_expires_at = null,
                state_since = now(), updated_at = now()
            where id = @taskId and attempt = @attempt and status = @delivering
              and not exists (select 1 from outbox_actions where task_id = @taskId and status = @pending)
            """,
            new
            {
                taskId = task,
                attempt,
                delivered = TaskStateNames.Name(TaskState.Delivered),
                delivering = DeliveringName,
                pending = OutboxStatusNames.Pending,
            },
            transaction,
            ct);

        return delivered == 0 ? [] : await PushPayloadsAsync(task, attempt, ct);
    }

    public async Task FailAsync(string error, TimeSpan? retryAfter, CancellationToken ct)
    {
        await WriteFailureAsync(
            connection, transaction, action.Id, action.TaskKey?.Value, action.Attempt, action.Type, error, retryAfter, ct);
        await transaction.CommitAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        await transaction.DisposeAsync();
        await connection.DisposeAsync();
    }

    internal static async Task WriteFailureAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, long id, long? taskId, int? attempt, OutboxActionType type,
        string error, TimeSpan? retryAfter, CancellationToken ct)
    {
        if (retryAfter is { } delay)
        {
            await connection.ExecuteAsync(
                """
                update outbox_actions
                set attempts = attempts + 1, last_error = @error, available_at = now() + @delay, updated_at = now()
                where id = @id
                """,
                new { id, error, delay },
                transaction,
                ct);
            return;
        }

        await connection.ExecuteAsync(
            """
            update outbox_actions
            set status = @failed, attempts = attempts + 1, last_error = @error, updated_at = now()
            where id = @id
            """,
            new { id, error, failed = OutboxStatusNames.Failed },
            transaction,
            ct);
        if (taskId is null)
        {
            return;
        }

        await connection.ExecuteAsync(
            """
            update outbox_actions set status = @skipped, updated_at = now()
            where task_id = @taskId and attempt = @attempt and status = @pending
            """,
            new { taskId, attempt, skipped = OutboxStatusNames.Skipped, pending = OutboxStatusNames.Pending },
            transaction,
            ct);
        await connection.ExecuteAsync(
            """
            update tasks
            set status = @needsHuman, status_reason = @reason, lease_owner = null, lease_expires_at = null,
                state_since = now(), updated_at = now()
            where id = @taskId and attempt = @attempt and status = @delivering
            """,
            new
            {
                taskId,
                attempt,
                reason = $"outbox action {type.KeyName} failed: {error}",
                needsHuman = TaskStateNames.Name(TaskState.NeedsHuman),
                delivering = DeliveringName,
            },
            transaction,
            ct);
    }

    private static string ResultJson(PullRequestRef? pullRequest, long? commentId)
    {
        var fields = new Dictionary<string, object>();
        if (pullRequest is not null)
        {
            fields["pullRequest"] = new { number = pullRequest.Number, url = pullRequest.Url.AbsoluteUri };
        }

        if (commentId is { } id)
        {
            fields["commentId"] = id;
        }

        return JsonSerializer.Serialize(fields);
    }

    private async Task<IReadOnlyList<PushBranchPayload>> PushPayloadsAsync(TaskKey task, int attempt, CancellationToken ct)
    {
        var payloads = await connection.QueryAsync<string>(
            """
            select payload::text from outbox_actions
            where task_id = @taskId and attempt = @attempt and type = @pushBranch and status = @done
            order by seq
            """,
            new
            {
                taskId = task,
                attempt,
                pushBranch = OutboxActionTypeNames.Name(OutboxActionType.PushBranch),
                done = OutboxStatusNames.Done,
            },
            transaction,
            ct);

        // The select reads no key. The pipeline writes the push of an attempt without a purpose, so this is the key of its row.
        var key = OutboxKeys.For(task, attempt, OutboxActionType.PushBranch);
        return [.. payloads.Select(json => (PushBranchPayload)OutboxPayloadCodec.Deserialize(
            key, OutboxActionType.PushBranch, json))];
    }
}
