using System.Text.Json;
using Cade.Adapters.Postgres.Intake;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Outbox;

internal sealed class PostgresOutboxClaim(
    NpgsqlConnection connection, NpgsqlTransaction transaction, OutboxAction action) : IOutboxClaim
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
        IssueNumber? issue = (action.Payload, result) switch
        {
            (CreateIssuePayload, OutboxResult.IssueCreated created) => created.Number,
            (CreateIssuePayload, _) => throw new InvalidOperationException("A create_issue action must return the issue."),
            _ => null,
        };

        await connection.ExecuteAsync(
            """
            update outbox_actions
            set status = @done, attempts = attempts + 1, last_error = null, result = @result::jsonb, updated_at = now()
            where id = @id
            """,
            new { id = action.Id, result = ResultJson(pullRequest, commentId, issue), done = OutboxStatusNames.Done },
            transaction,
            ct);

        if (action.Payload is CreateIssuePayload create && issue is { } number)
        {
            await RecordCreatedIssueAsync(create, number, ct);
        }

        IReadOnlyList<PushBranchPayload> pushes = [];
        if (action.TaskKey is { } task && action.Attempt is { } attempt)
        {
            pushes = await CompleteTaskPartAsync(task, attempt, pullRequest, ct);
        }

        await transaction.CommitAsync(ct);
        return pushes;
    }

    public async Task FailAsync(string error, TimeSpan? retryAfter, CancellationToken ct)
    {
        var failure = new OutboxFailure(
            Id: action.Id, IdempotencyKey: action.IdempotencyKey, Task: action.TaskKey, Attempt: action.Attempt,
            Type: action.Type, Error: error);
        if (retryAfter is { } delay)
        {
            await RetryLaterAsync(connection, transaction, failure, delay, ct);
        }
        else
        {
            await FailForGoodAsync(connection, transaction, failure, ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        await transaction.DisposeAsync();
        await connection.DisposeAsync();
    }

    internal static async Task RetryLaterAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, OutboxFailure failure, TimeSpan delay, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update outbox_actions
            set attempts = attempts + 1, last_error = @error, available_at = now() + @delay, updated_at = now()
            where id = @id
            """,
            new { id = failure.Id, error = failure.Error, delay },
            transaction,
            ct);
    }

    internal static async Task FailForGoodAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, OutboxFailure failure, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update outbox_actions
            set status = @failed, attempts = attempts + 1, last_error = @error, updated_at = now()
            where id = @id
            """,
            new { id = failure.Id, error = failure.Error, failed = OutboxStatusNames.Failed },
            transaction,
            ct);
        if (failure is { Task: { } task, Attempt: { } attempt })
        {
            await ParkTaskAsync(connection, transaction, failure, task, attempt, ct);
        }
    }

    private static string ResultJson(PullRequestRef? pullRequest, long? commentId, IssueNumber? issue)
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

        if (issue is { } number)
        {
            fields["issue"] = number.Value;
        }

        return JsonSerializer.Serialize(fields);
    }

    /// <summary>
    /// Runs in the transaction of the completion, so a crash after the create cannot lose why CADE labelled the issue.
    /// The intake may ingest the issue between the create and the completion and write the row as the owner's.
    /// The issue is still CADE's, because the number came from CADE's own create or its marker search by the token's user.
    /// So the upsert takes the row over and leaves its task_id as it is.
    /// </summary>
    private async Task RecordCreatedIssueAsync(CreateIssuePayload payload, IssueNumber number, CancellationToken ct)
    {
        var repo = TaskSql.LowercaseRepository(payload.Repository);
        await connection.ExecuteAsync(
            """
            insert into issues (repo, number, created_by, approved_by_comment_id, replaces_task_id, finding_id)
            values (@repo, @number, @cade, @approvedBy, @replaces, @finding)
            on conflict (repo, number) do update
            set created_by = excluded.created_by, approved_by_comment_id = excluded.approved_by_comment_id,
                replaces_task_id = excluded.replaces_task_id, finding_id = excluded.finding_id
            where issues.created_by = @owner
            """,
            new
            {
                repo,
                number = number.Value,
                cade = IssueCreatorNames.Cade,
                owner = IssueCreatorNames.Owner,
                approvedBy = payload.ApprovedByCommentId,
                replaces = payload.ReplacesTask?.Value,
                finding = payload.Finding?.Value,
            },
            transaction,
            ct);
        if (payload.Finding is { } filed)
        {
            await connection.ExecuteAsync(
                """
                update findings set issue_id = (select id from issues where repo = @repo and number = @number)
                where id = @finding
                """,
                new { repo, number, finding = filed.Value },
                transaction,
                ct);
        }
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

    /// <summary>
    /// An epic waits for the owner once its proposal is posted.
    /// So a lost proposal parks it from <see cref="TaskState.AwaitingDecision"/>.
    /// The label of the proposal has a key of its own and parks nothing, because the owner can still read the proposal.
    /// </summary>
    private static async Task ParkTaskAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, OutboxFailure failure, TaskKey task, int attempt,
        CancellationToken ct)
    {
        var from = failure.IdempotencyKey == SplitComment.KeyOf(task, attempt)
            ? TaskState.AwaitingDecision
            : TaskState.Delivering;
        TaskTransitions.Ensure(from, TaskState.NeedsHuman);
        await connection.ExecuteAsync(
            """
            update outbox_actions set status = @skipped, updated_at = now()
            where task_id = @taskId and attempt = @attempt and status = @pending
            """,
            new { taskId = task, attempt, skipped = OutboxStatusNames.Skipped, pending = OutboxStatusNames.Pending },
            transaction,
            ct);
        await connection.ExecuteAsync(
            """
            update tasks
            set status = @needsHuman, status_reason = @reason, lease_owner = null, lease_expires_at = null,
                state_since = now(), updated_at = now()
            where id = @taskId and attempt = @attempt and status = @from
            """,
            new
            {
                taskId = task,
                attempt,
                reason = $"outbox action {failure.Type.KeyName} failed: {failure.Error}",
                needsHuman = TaskStateNames.Name(TaskState.NeedsHuman),
                from = TaskStateNames.Name(from),
            },
            transaction,
            ct);
    }

    /// <summary>
    /// The select reads no key.
    /// The key built here is that of the row, because the pipeline writes the push of an attempt without a purpose.
    /// </summary>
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

        var key = OutboxKeys.For(task, attempt, OutboxActionType.PushBranch);
        return [.. payloads.Select(json => (PushBranchPayload)OutboxPayloadCodec.Deserialize(
            key, OutboxActionType.PushBranch, json))];
    }
}
