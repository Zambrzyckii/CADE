using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres.Intake;

internal sealed class PostgresIssueLedger(NpgsqlDataSource db) : IIssueLedger
{
    public async Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = (await connection.QueryAsync<IssueTaskRow>(new CommandDefinition(
            """
            select t.id as task_id, t.slug, i.id as issue_row, i.number as issue, t.status, t.attempt, t.state_since,
                   t.status_reason, t.pull_request_number, t.merge_state
            from issues i join tasks t on t.id = i.task_id
            where i.repo = @repo
            order by i.number
            """,
            new { repo = TaskSql.LowercaseRepository(repository) },
            cancellationToken: ct))).ToList();

        var keys = rows.ToDictionary(
            row => row.TaskId, row => FailureReportKey(new TaskKey(row.TaskId), row.Attempt, TaskSql.ToUtc(row.StateSince)));
        var reported = (await connection.QueryAsync<string>(new CommandDefinition(
            """select idempotency_key from outbox_actions where idempotency_key = any(@keys)""",
            new { keys = keys.Values.ToArray() },
            cancellationToken: ct))).ToHashSet();

        return [.. rows.Select(row => new IssueTask(
            Key: new TaskKey(row.TaskId),
            Id: TaskSql.StoredSlug(row.Slug),
            IssueKey: new IssueKey(row.IssueRow),
            Issue: new IssueNumber(row.Issue),
            State: TaskSql.StoredState(key: row.Slug, status: row.Status),
            Attempt: row.Attempt,
            StateSince: TaskSql.ToUtc(row.StateSince),
            StateReason: row.StatusReason,
            PullRequest: TaskSql.StoredLink(key: row.Slug, number: row.PullRequestNumber, mergeState: row.MergeState),
            FailureReported: reported.Contains(keys[row.TaskId])))];
    }

    public async Task<IssueKey> RecordIssueAsync(RepositoryId repository, IssueNumber number, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return new IssueKey(await connection.QuerySingleAsync<long>(new CommandDefinition(
            """
            insert into issues (repo, number) values (@repo, @number)
            on conflict (repo, number) do update set repo = issues.repo
            returning id
            """,
            new { repo = TaskSql.LowercaseRepository(repository), number },
            cancellationToken: ct)));
    }

    public async Task<TransitionResult> CloseAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            """select status from tasks where id = @taskId for no key update""",
            new { taskId = task },
            transaction,
            cancellationToken: ct));
        if (status is null)
        {
            return new TransitionResult.Missing();
        }

        var current = TaskSql.StoredState(key: TaskSql.KeyOf(task.Value), status: status);
        if (current == TaskState.Closed)
        {
            return new TransitionResult.AlreadyThere(current);
        }

        if (!TaskTransitions.IsAllowed(current, TaskState.Closed))
        {
            return new TransitionResult.NotApplicable(current);
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            update tasks
            set status = 'closed', status_reason = 'issue closed', state_since = now(), updated_at = now()
            where id = @taskId
            """,
            new { taskId = task },
            transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);
        return new TransitionResult.Applied(From: current, To: TaskState.Closed);
    }

    public async Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var recorded = await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at)
            values (@commentId, @taskId, @attempt, @command, @argument, @commentedAt)
            on conflict (comment_id) do nothing
            """,
            new
            {
                commentId = command.CommentId,
                taskId = command.TaskKey,
                attempt = command.Attempt,
                command = OwnerCommandKindNames.Name(command.Kind),
                argument = command.Text,
                commentedAt = command.CommentedAt.ToUniversalTime(),
            },
            transaction,
            cancellationToken: ct));

        var task = await connection.QuerySingleAsync<CommandTargetRow>(new CommandDefinition(
            """select status, attempt, merge_state from tasks where id = @taskId for no key update""",
            new { taskId = command.TaskKey },
            transaction,
            cancellationToken: ct));
        var state = TaskSql.StoredState(key: TaskSql.KeyOf(command.TaskKey.Value), status: task.Status);
        if (recorded == 0)
        {
            return new TransitionResult.AlreadyThere(state);
        }

        if (task.Attempt != command.Attempt || !Fits(command.Kind, state, task.MergeState))
        {
            await transaction.RollbackAsync(ct);
            return new TransitionResult.NotApplicable(state);
        }

        TaskTransitions.Ensure(state, TaskState.Queued);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            update tasks
            set spec = spec || @appendix, status = 'queued', state_since = now(), status_reason = null,
                available_at = now(), max_attempt = attempt + @grant, updated_at = now(),
                retried_at = case when @retry then @commentedAt else retried_at end
            where id = @taskId
            """,
            new
            {
                taskId = command.TaskKey,
                appendix,
                grant = TaskSql.RetryGrant,
                retry = command.Kind == OwnerCommandKind.Retry,
                commentedAt = command.CommentedAt.ToUniversalTime(),
            },
            transaction,
            cancellationToken: ct));
        await TaskSql.InsertActionsAsync(
            connection, transaction, command.TaskKey, command.Attempt,
            [.. actions.Select(action => new NewOutboxAction(action.Type, action.Payload, action.Purpose))], ct);

        await transaction.CommitAsync(ct);
        return new TransitionResult.Applied(From: state, To: TaskState.Queued);
    }

    private static string FailureReportKey(TaskKey task, int attempt, DateTimeOffset stateSince) =>
        OutboxKeys.For(task, attempt, OutboxActionType.PostComment, FailureComment.PurposeFor(stateSince));

    private static bool Fits(OwnerCommandKind kind, TaskState state, string? mergeState) => kind switch
    {
        OwnerCommandKind.Answer => state == TaskState.AwaitingAnswer,
        OwnerCommandKind.Retry => state == TaskState.NeedsHuman,
        OwnerCommandKind.Fix => state == TaskState.Delivered && mergeState == PullRequestStateNames.Name(PullRequestState.Open),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private sealed class IssueTaskRow
    {
        public long TaskId { get; set; }

        public string Slug { get; set; } = "";

        public long IssueRow { get; set; }

        public int Issue { get; set; }

        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public DateTime StateSince { get; set; }

        public string? StatusReason { get; set; }

        public int? PullRequestNumber { get; set; }

        public string? MergeState { get; set; }
    }

    private sealed class CommandTargetRow
    {
        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public string? MergeState { get; set; }
    }
}
