using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery.Epics;
using Cade.Adapters.Postgres.Delivery.ExternalReview;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Delivery;
using Cade.Application.Delivery.Epics;
using Cade.Application.Delivery.ExternalReview;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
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

    public async Task<IReadOnlyList<EpicStatus>> EpicsAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return await EpicSql.ReadAsync(connection, ct);
    }

    public async Task<IReadOnlyList<ReviewWindow>> ClosedReviewWindowsAsync(DateTimeOffset closedBefore, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return await ReviewRoundSql.ClosedWindowsAsync(connection, closedBefore, ct);
    }

    public async Task<ReviewRoundResult> RecordReviewRoundAsync(
        ReviewRound round, string appendix, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Delivered, TaskState.Queued);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await ReviewRoundSql.LockTaskAsync(connection, transaction, round.TaskKey, ct);
        if (await ReviewRoundSql.HasWrittenFixAsync(connection, transaction, round.TaskKey, ct))
        {
            return ReviewRoundResult.FixWaits;
        }

        if (!await ReviewRoundSql.InsertRoundAsync(connection, transaction, round, ct))
        {
            return ReviewRoundResult.Recorded;
        }

        var result = ReviewRoundResult.Recorded;
        if (round.Started)
        {
            if (await ReviewRoundSql.QueueRoundAsync(connection, transaction, round, appendix, ct) is { } attempt)
            {
                await TaskSql.InsertActionsAsync(connection, transaction, round.TaskKey, attempt, actions, ct);
                result = ReviewRoundResult.Started;
            }
            else
            {
                await ReviewRoundSql.MarkNotStartedAsync(connection, transaction, round, ct);
                result = ReviewRoundResult.TaskMovedOn;
            }
        }

        await transaction.CommitAsync(ct);
        return result;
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
                where p.merge_state = @closed or (p.status = @closedState and p.merge_state is null)
                order by d.task_id, p.id) b
            where t.id = b.task_id and t.status = @queued
            returning t.slug as task_slug, b.slug as dependency_slug
            """,
            new
            {
                closed = PullRequestStateNames.Name(PullRequestState.Closed),
                closedState = TaskStateNames.Name(TaskState.Closed),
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

    public async Task<TaskState?> FindTaskStateAsync(
        RepositoryId repository, PullRequestNumber pullRequest, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(
            """
            select status
            from tasks
            where lower(repo) = @repo and pull_request_number = @number
            order by created_at desc, id desc
            limit 1
            """,
            new { repo = TaskSql.LowercaseRepository(repository), number = pullRequest.Value },
            transaction: null,
            ct);
        return status is null ? null : TaskSql.StoredState(key: $"{repository}#{pullRequest.Value}", status: status);
    }

    public async Task<MergeDecisionCounts> RecentMergeDecisionsAsync(RepositoryId repository, int take, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await connection.QuerySingleAsync<MergeDecisionCountsRow>(
            """
            select count(*)::int as total, (count(*) filter (where decision = @mergedAsIs))::int as merged_as_is
            from (
                select d.decision
                from decisions d join tasks t on t.id = d.task_id
                where lower(t.repo) = @repo and d.action = @mergeAction and d.decision is not null
                order by d.decided_at desc, d.id desc
                limit @take) recent
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(repository),
                mergeAction = DecisionNames.MergeAction,
                mergedAsIs = MergeDecisionNames.Name(MergeDecision.MergedAsIs),
                take,
            },
            transaction: null,
            ct);
        return new MergeDecisionCounts(Total: row.Total, MergedAsIs: row.MergedAsIs);
    }

    // The refusal is an InvalidInputException, because TaskSql.Stored wraps no other type.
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

    private static async Task DecideAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, PullRequestSnapshot state, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update decisions d
            set decided_at = now(),
                decision = case
                    when @pullRequestClosed then @closed
                    when d.reviewed_sha = @head
                         and not exists (select 1 from owner_commands c where c.task_id = d.task_id and c.command = @fix)
                        then @mergedAsIs
                    else @mergedAfterChanges
                end
            where d.task_id = @taskId and d.action = @mergeAction and d.decision is null
            """,
            new
            {
                taskId = task,
                pullRequestClosed = state.State == PullRequestState.Closed,
                head = state.HeadCommit.Value,
                fix = OwnerCommandKindNames.Name(OwnerCommandKind.Fix),
                closed = MergeDecisionNames.Name(MergeDecision.Closed),
                mergedAsIs = MergeDecisionNames.Name(MergeDecision.MergedAsIs),
                mergedAfterChanges = MergeDecisionNames.Name(MergeDecision.MergedAfterChanges),
                mergeAction = DecisionNames.MergeAction,
            },
            transaction,
            ct);
    }
}
