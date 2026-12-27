using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Delivery.ExternalReview;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Delivery.ExternalReview;

internal static class ReviewRoundSql
{
    private static readonly string[] WrittenNames = [OutboxStatusNames.Pending, OutboxStatusNames.Done];

    internal static async Task<IReadOnlyList<ReviewWindow>> ClosedWindowsAsync(
        NpgsqlConnection connection, DateTimeOffset closedBefore, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<ReviewWindowRow>(
            """
            select t.id, t.slug, t.attempt, t.repo, t.pull_request_number, t.state_since,
                exists (select 1 from issues i where i.task_id = t.id) as listens_to_owner
            from tasks t
            where t.status = @delivered and t.merge_state = @open and t.state_since < @closedBefore
              and not exists (
                  select 1 from review_rounds r
                  where r.task_id = t.id and r.pull_request_number = t.pull_request_number)
              and not exists (
                  select 1 from outbox_actions a
                  where a.task_id = t.id and a.attempt = t.attempt and a.type = @postCommand and a.status = @pending)
            order by t.id
            """,
            new
            {
                delivered = TaskStateNames.Name(TaskState.Delivered),
                open = PullRequestStateNames.Name(PullRequestState.Open),
                closedBefore = closedBefore.ToUniversalTime(),
                postCommand = OutboxActionTypeNames.Name(OutboxActionType.PostCommand),
                pending = OutboxStatusNames.Pending,
            },
            transaction: null,
            ct);
        return [.. rows.Select(row => new ReviewWindow(
            TaskKey: new TaskKey(row.Id),
            Task: TaskSql.StoredSlug(row.Slug),
            Attempt: row.Attempt,
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            PullRequestNumber: new PullRequestNumber(row.PullRequestNumber),
            StateSince: TaskSql.ToUtc(row.StateSince),
            ListensToOwner: row.ListensToOwner))];
    }

    internal static async Task LockTaskAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """select id from tasks where id = @taskId for update""", new { taskId = task }, transaction, ct);
    }

    internal static async Task<bool> HasWrittenFixAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, CancellationToken ct)
    {
        return await connection.QuerySingleAsync<bool>(
            """
            select exists (
                select 1 from outbox_actions a join tasks t on t.id = a.task_id and t.attempt = a.attempt
                where t.id = @taskId and a.type = @postCommand and a.payload ->> 'kind' = @fix
                  and a.status = any(@written) and a.created_at >= t.state_since)
            """,
            new
            {
                taskId = task,
                postCommand = OutboxActionTypeNames.Name(OutboxActionType.PostCommand),
                fix = OwnerCommandKindNames.Name(OwnerCommandKind.Fix),
                written = WrittenNames,
            },
            transaction,
            ct);
    }

    internal static async Task<bool> InsertRoundAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, ReviewRound round, CancellationToken ct)
    {
        var inserted = await connection.ExecuteAsync(
            """
            insert into review_rounds
                (task_id, pull_request_number, window_closed_at, started, reviewer_ids, texts, request)
            values (@taskId, @number, @windowClosedAt, @started, @reviewerIds, @texts::jsonb, @request)
            on conflict (task_id, pull_request_number) do nothing
            """,
            new
            {
                taskId = round.TaskKey,
                number = round.PullRequestNumber,
                windowClosedAt = round.WindowClosedAt.ToUniversalTime(),
                started = round.Started,
                reviewerIds = round.ReviewerIds.ToArray(),
                texts = ReviewTextCodec.Serialize(round.Texts),
                request = round.Request,
            },
            transaction,
            ct);
        return inserted > 0;
    }

    internal static async Task<int?> QueueRoundAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, ReviewRound round, string appendix, CancellationToken ct)
    {
        return await connection.QuerySingleOrDefaultAsync<int?>(
            """
            update tasks
            set spec = spec || @appendix, status = @queued, state_since = now(), status_reason = null,
                available_at = now(), max_attempt = attempt + @grant, continuation_source = @externalReview,
                updated_at = now()
            where id = @taskId and status = @delivered and merge_state = @open and pull_request_number = @number
            returning attempt
            """,
            new
            {
                taskId = round.TaskKey,
                number = round.PullRequestNumber,
                appendix,
                grant = TaskSql.RetryGrant,
                externalReview = ContinuationSourceNames.Name(ContinuationSource.ExternalReview),
                queued = TaskStateNames.Name(TaskState.Queued),
                delivered = TaskStateNames.Name(TaskState.Delivered),
                open = PullRequestStateNames.Name(PullRequestState.Open),
            },
            transaction,
            ct);
    }

    internal static async Task MarkNotStartedAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, ReviewRound round, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update review_rounds set started = false where task_id = @taskId and pull_request_number = @number
            """,
            new { taskId = round.TaskKey, number = round.PullRequestNumber },
            transaction,
            ct);
    }
}
