using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Intake.Commands;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Intake;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.FiledIssues;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Intake;

internal sealed class PostgresIssueLedger(NpgsqlDataSource db) : IIssueLedger
{
    private const string DecisionsTable = "decisions";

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

        var reportKey = (IssueTaskRow row) =>
            FailureReportKey(new TaskKey(row.TaskId), row.Attempt, TaskSql.ToUtc(row.StateSince));
        var keys = rows.ToDictionary(row => row.TaskId, reportKey);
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

    public async Task<bool> IsAppliedAsync(CommentId comment, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return await connection.QuerySingleAsync<bool>(
            "select exists (select 1 from owner_commands where comment_id = @comment)",
            new { comment },
            transaction: null,
            ct);
    }

    public async Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var recorded = await OwnerCommandSql.RecordAsync(connection, transaction, command, ct);

        var task = await OwnerCommandSql.LockTargetAsync(connection, transaction, command, ct);
        var state = TaskSql.StoredState(key: TaskSql.KeyOf(command.TaskKey.Value), status: task.Status);
        if (recorded == 0)
        {
            return new TransitionResult.AlreadyThere(state);
        }

        if (task.Attempt != command.Attempt || !OwnerCommandSql.Fits(command.Kind, state, task))
        {
            await transaction.RollbackAsync(ct);
            return new TransitionResult.NotApplicable(state);
        }

        var next = command.Kind == OwnerCommandKind.Approve ? TaskState.Closed : TaskState.Queued;
        TaskTransitions.Ensure(state, next);
        if (command.Kind is OwnerCommandKind.Approve or OwnerCommandKind.Reject)
        {
            await OwnerCommandSql.DecideSplitAsync(connection, transaction, command, ct);
        }

        if (next == TaskState.Closed)
        {
            await OwnerCommandSql.CloseApprovedAsync(connection, transaction, command.TaskKey, ct);
        }
        else
        {
            await OwnerCommandSql.QueueAsync(connection, transaction, command, appendix, ct);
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

    private static string FailureReportKey(TaskKey task, int attempt, DateTimeOffset stateSince) =>
        OutboxKeys.For(task, attempt, OutboxActionType.PostComment, FailureComment.PurposeFor(stateSince));
}
