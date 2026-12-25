using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Intake;

internal sealed class PostgresIssueLedger(NpgsqlDataSource db) : IIssueLedger
{
    private const string DecisionsTable = "decisions";
    private const string SplitApprovedReason = "split approved";

    public async Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = (await connection.QueryAsync<IssueTaskRow>(
            """
            select t.id as task_id, t.slug, i.id as issue_row, i.number as issue, t.status, t.attempt, t.state_since,
                   t.status_reason, t.pull_request_number, t.merge_state,
                   (select max(p.number) from issues p where p.replaces_task_id = t.id) as proposed_split,
                   exists (select 1 from outbox_actions a
                           where a.task_id = t.id and a.type = @createIssue and a.status = @pending) as proposal_pending
            from issues i join tasks t on t.id = i.task_id
            where i.repo = @repo
            order by i.number
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(repository),
                createIssue = OutboxActionTypeNames.Name(OutboxActionType.CreateIssue),
                pending = OutboxStatusNames.Pending,
            },
            transaction: null,
            ct)).ToList();

        var keys = rows.ToDictionary(
            row => row.TaskId, row => FailureReportKey(new TaskKey(row.TaskId), row.Attempt, TaskSql.ToUtc(row.StateSince)));
        var reported = (await connection.QueryAsync<string>(
            """select idempotency_key from outbox_actions where idempotency_key = any(@keys)""",
            new { keys = keys.Values.ToArray() },
            transaction: null,
            ct)).ToHashSet();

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
            FailureReported: reported.Contains(keys[row.TaskId]))
        {
            ProposedSplit = row.ProposedSplit is { } number ? new IssueNumber(number) : null,
            ProposalPending = row.ProposalPending,
        })];
    }

    public async Task<IssueKey> RecordIssueAsync(RepositoryId repository, IssueNumber number, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return new IssueKey(await connection.QuerySingleAsync<long>(
            """
            insert into issues (repo, number) values (@repo, @number)
            on conflict (repo, number) do update set repo = issues.repo
            returning id
            """,
            new { repo = TaskSql.LowercaseRepository(repository), number },
            transaction: null,
            ct));
    }

    public async Task<TransitionResult> CloseAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(
            """select status from tasks where id = @taskId for no key update""",
            new { taskId = task },
            transaction,
            ct);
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

        await connection.ExecuteAsync(
            """
            update tasks
            set status = @closed, status_reason = 'issue closed', state_since = now(), updated_at = now()
            where id = @taskId
            """,
            new { taskId = task, closed = TaskStateNames.Name(TaskState.Closed) },
            transaction,
            ct);
        await transaction.CommitAsync(ct);
        return new TransitionResult.Applied(From: current, To: TaskState.Closed);
    }

    public async Task<IReadOnlyList<FiledIssue>> FiledIssuesAsync(RepositoryId repository, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<FiledIssueRow>(
            """
            select d.finding_id, i.number as issue
            from decisions d join issues i on i.finding_id = d.finding_id
            where i.repo = @repo and d.action = @fileFinding and d.decision is null
            order by i.number
            """,
            new { repo = TaskSql.LowercaseRepository(repository), fileFinding = DecisionNames.FileFindingAction },
            transaction: null,
            ct);
        return [.. rows.Select(row => new FiledIssue(new FindingKey(row.FindingId), new IssueNumber(row.Issue)))];
    }

    public Task<FindingDecisionResult> AcceptFindingAsync(FindingKey finding, CancellationToken ct) =>
        DecideFindingAsync(finding, DecisionNames.Accepted, ct);

    public Task<FindingDecisionResult> RejectFindingAsync(FindingKey finding, CancellationToken ct) =>
        DecideFindingAsync(finding, DecisionNames.Rejected, ct);

    /// <summary>
    /// The read of the payload names a broken one by the plan run, because the payload is the split that run recorded.
    /// </summary>
    public async Task<SplitProposal?> OpenSplitAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<OpenSplitRow>(
            """
            select proposal_run_id, payload::text as payload from decisions
            where task_id = @taskId and action = @approveSplit and decision is null
            """,
            new { taskId = task, approveSplit = DecisionNames.ApproveSplitAction },
            transaction: null,
            ct);
        if (row is null)
        {
            return null;
        }

        var run = row.ProposalRunId ?? throw new StoredDataException(
            table: DecisionsTable, key: TaskSql.KeyOf(task.Value), reason: "its open split names no plan run");
        return RunEvidenceCodec.ReadSplit(
            run: run,
            json: row.Payload ?? throw new StoredDataException(
                table: DecisionsTable, key: TaskSql.KeyOf(task.Value), reason: "its open split has no payload"));
    }

    public async Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var recorded = await connection.ExecuteAsync(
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
            ct);

        var task = await connection.QuerySingleAsync<CommandTargetRow>(
            """
            select status, attempt, merge_state,
                exists (select 1 from decisions d
                        where d.task_id = tasks.id and d.action = @approveSplit and d.decision is null) as open_split
            from tasks where id = @taskId for no key update
            """,
            new { taskId = command.TaskKey, approveSplit = DecisionNames.ApproveSplitAction },
            transaction,
            ct);
        var state = TaskSql.StoredState(key: TaskSql.KeyOf(command.TaskKey.Value), status: task.Status);
        if (recorded == 0)
        {
            return new TransitionResult.AlreadyThere(state);
        }

        if (task.Attempt != command.Attempt || !Fits(command.Kind, state, task))
        {
            await transaction.RollbackAsync(ct);
            return new TransitionResult.NotApplicable(state);
        }

        var next = command.Kind == OwnerCommandKind.Approve ? TaskState.Closed : TaskState.Queued;
        TaskTransitions.Ensure(state, next);
        if (command.Kind is OwnerCommandKind.Approve or OwnerCommandKind.Reject)
        {
            await DecideSplitAsync(connection, transaction, command, ct);
        }

        if (next == TaskState.Closed)
        {
            await CloseApprovedAsync(connection, transaction, command.TaskKey, ct);
        }
        else
        {
            await QueueAsync(connection, transaction, command, appendix, ct);
        }

        await TaskSql.InsertActionsAsync(
            connection, transaction, command.TaskKey, command.Attempt,
            [.. actions.Select(action => new NewOutboxAction(action.Type, action.Payload, action.Purpose))], ct);

        await transaction.CommitAsync(ct);
        return new TransitionResult.Applied(From: state, To: next);
    }

    private async Task<FindingDecisionResult> DecideFindingAsync(FindingKey finding, string decision, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var decided = await connection.ExecuteAsync(
            """
            update decisions set decision = @decision, decided_at = now()
            where finding_id = @finding and action = @fileFinding and decision is null
            """,
            new { finding = finding.Value, fileFinding = DecisionNames.FileFindingAction, decision },
            transaction: null,
            ct);
        return decided == 0 ? FindingDecisionResult.AlreadyDecided : FindingDecisionResult.Decided;
    }

    private static async Task DecideSplitAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, OwnerCommand command, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update decisions set decision = @decision, decided_at = now()
            where task_id = @taskId and action = @approveSplit and decision is null
            """,
            new
            {
                taskId = command.TaskKey,
                approveSplit = DecisionNames.ApproveSplitAction,
                decision = command.Kind == OwnerCommandKind.Approve ? DecisionNames.Approved : DecisionNames.Rejected,
            },
            transaction,
            ct);
    }

    private static async Task CloseApprovedAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update tasks
            set status = @closed, status_reason = @reason, state_since = now(), updated_at = now()
            where id = @taskId
            """,
            new { taskId = task, closed = TaskStateNames.Name(TaskState.Closed), reason = SplitApprovedReason },
            transaction,
            ct);
    }

    private static async Task QueueAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, OwnerCommand command, string appendix,
        CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update tasks
            set spec = spec || @appendix, status = @queued, state_since = now(), status_reason = null,
                available_at = now(), max_attempt = attempt + @grant, updated_at = now(),
                continuation_source = case when @asksForChange then @owner else continuation_source end,
                retried_at = case when @retry then @commentedAt else retried_at end
            where id = @taskId
            """,
            new
            {
                taskId = command.TaskKey,
                appendix,
                grant = TaskSql.RetryGrant,
                owner = ContinuationSourceNames.Name(ContinuationSource.Owner),
                asksForChange = AsksForChange(command),
                retry = command.Kind == OwnerCommandKind.Retry,
                commentedAt = command.CommentedAt.ToUniversalTime(),
                queued = TaskStateNames.Name(TaskState.Queued),
            },
            transaction,
            ct);
    }

    /// <summary>
    /// An answer and a /retry without text carry on with what the task was doing, so an external review round stays one.
    /// </summary>
    private static bool AsksForChange(OwnerCommand command) => command.Kind switch
    {
        OwnerCommandKind.Fix or OwnerCommandKind.Reject => true,
        OwnerCommandKind.Retry => command.Text.Length > 0,
        _ => false,
    };

    private static string FailureReportKey(TaskKey task, int attempt, DateTimeOffset stateSince) =>
        OutboxKeys.For(task, attempt, OutboxActionType.PostComment, FailureComment.PurposeFor(stateSince));

    private static bool Fits(OwnerCommandKind kind, TaskState state, CommandTargetRow task) => kind switch
    {
        OwnerCommandKind.Answer => state == TaskState.AwaitingAnswer,
        OwnerCommandKind.Retry => state == TaskState.NeedsHuman,
        OwnerCommandKind.Fix =>
            state == TaskState.Delivered && task.MergeState == PullRequestStateNames.Name(PullRequestState.Open),
        OwnerCommandKind.Approve or OwnerCommandKind.Reject => state == TaskState.AwaitingDecision && task.OpenSplit,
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

        public int? ProposedSplit { get; set; }

        public bool ProposalPending { get; set; }
    }

    private sealed class FiledIssueRow
    {
        public long FindingId { get; set; }

        public int Issue { get; set; }
    }

    private sealed class CommandTargetRow
    {
        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public string? MergeState { get; set; }

        public bool OpenSplit { get; set; }
    }

    private sealed class OpenSplitRow
    {
        public string? ProposalRunId { get; set; }

        public string? Payload { get; set; }
    }
}
