using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Queue.Claiming;
using Cade.Adapters.Postgres.Queue.Enqueueing;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Queue.Recovery;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Queue;

internal sealed class PostgresTaskQueue(NpgsqlDataSource db) : ITaskQueue
{
    private static readonly string[] LeasedNames = [.. TaskStates.Leased.Select(TaskStateNames.Name)];
    internal static readonly string QueuedName = TaskStateNames.Name(TaskState.Queued);
    private static readonly string NeedsHumanName = TaskStateNames.Name(TaskState.NeedsHuman);

    public async Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct)
    {
        var fromIssue = task.Source == TaskSource.GitHubIssue;
        if (!fromIssue && IssueTaskIds.ReservedMessage(task.Spec.Id) is { } reserved)
        {
            throw new InvalidInputException(reserved);
        }

        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        if (await EnqueueSql.InsertTaskAsync(connection, transaction, task, ct) is not { } id)
        {
            return await EnqueueSql.ExistingAsync(connection, transaction, task, ct);
        }

        await EnqueueSql.LinkAsync(connection, transaction, id, task.Spec, ct);
        if (fromIssue)
        {
            await EnqueueSql.LinkIssueAsync(connection, transaction, id, task, ct);
        }

        await transaction.CommitAsync(ct);
        return new EnqueueResult(new TaskKey(id), true, TaskState.Queued);
    }

    public async Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await ClaimSql.TakeNextAsync(connection, holder, duration, ct);
        if (row is null)
        {
            return null;
        }

        return ClaimSql.ToClaim(row, holder);
    }

    public async Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update tasks set lease_expires_at = now() + @duration, updated_at = now()
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = any(@leased)
            """,
            new { taskId = lease.TaskKey, attempt = lease.Attempt, owner = lease.Holder, duration, leased = LeasedNames },
            transaction: null,
            ct);
        if (updated == 0)
        {
            throw new LeaseLostException(lease);
        }
    }

    public async Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(from, to);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await MoveAsync(connection, transaction, lease, from, to, reason, ct);
        await TaskSql.InsertActionsAsync(connection, transaction, lease.TaskKey, lease.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task DeliverAsync(
        Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Gated, TaskState.Delivering);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await MoveAsync(connection, transaction, lease, TaskState.Gated, TaskState.Delivering, null, ct);
        if (proposal is not null)
        {
            await ProposalSql.InsertProposalAsync(connection, transaction, lease.TaskKey, proposal, ct);
        }

        await TaskSql.InsertActionsAsync(connection, transaction, lease.TaskKey, lease.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task ProposeSplitAsync(
        Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Running, TaskState.AwaitingDecision);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await MoveAsync(connection, transaction, lease, TaskState.Running, TaskState.AwaitingDecision, reason, ct);
        await ProposalSql.InsertSplitAsync(connection, transaction, lease.TaskKey, split, ct);
        await TaskSql.InsertActionsAsync(connection, transaction, lease.TaskKey, lease.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct)
    {
        TaskTransitions.Ensure(from, TaskState.Queued);
        TaskTransitions.Ensure(from, TaskState.NeedsHuman);
        await using var connection = await db.OpenAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(
            """
            update tasks
            set status = case when attempt >= max_attempt + @grant then @needsHuman else @queued end,
                status_reason = case when attempt >= max_attempt + @grant then @reason || ', no attempts left' else @reason end,
                available_at = case when attempt >= max_attempt + @grant then available_at else now() + @delay end,
                max_attempt = max_attempt + @grant,
                lease_owner = null, lease_expires_at = null, state_since = now(), updated_at = now()
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = @from
            returning status
            """,
            new
            {
                taskId = lease.TaskKey,
                attempt = lease.Attempt,
                owner = lease.Holder,
                from = TaskStateNames.Name(from),
                reason,
                delay,
                grant = spendsAttempt ? 0 : 1,
                needsHuman = NeedsHumanName,
                queued = QueuedName,
            },
            transaction: null,
            ct);
        return status is null
            ? throw new LeaseLostException(lease)
            : TaskSql.StoredState(key: TaskSql.KeyOf(lease.TaskKey.Value), status: status);
    }

    public async Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<ReapedRow>(
            """
            update tasks
            set status = case when attempt >= max_attempt then @needsHuman else @queued end,
                status_reason = case when attempt >= max_attempt then 'lease expired, no attempts left' else 'lease expired' end,
                available_at = case when attempt >= max_attempt then available_at else now() end,
                lease_owner = null, lease_expires_at = null, state_since = now(), updated_at = now()
            where lease_expires_at < now() and status = any(@leased)
            returning id, status
            """,
            new { leased = LeasedNames, needsHuman = NeedsHumanName, queued = QueuedName },
            transaction: null,
            ct);
        return [.. rows.Select(row => new ReapedTask(
            new TaskKey(row.Id), TaskSql.StoredState(key: TaskSql.KeyOf(row.Id), status: row.Status)))];
    }

    public async Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var requeued = await connection.QuerySingleOrDefaultAsync<string>(
            """
            update tasks
            set status = @queued, status_reason = null, available_at = now(), max_attempt = attempt + @grant,
                state_since = now(), retried_at = now(), updated_at = now()
            where slug = @slug and status = @needsHuman
            returning status
            """,
            new { slug = task.Value, grant = TaskSql.RetryGrant, queued = QueuedName, needsHuman = NeedsHumanName },
            transaction: null,
            ct);
        if (requeued is not null)
        {
            return new TransitionResult.Applied(
                From: TaskState.NeedsHuman, To: TaskSql.StoredState(key: task.Value, status: requeued));
        }

        return await StateOfAsync(task, ct) is { } current
            ? new TransitionResult.NotApplicable(current)
            : new TransitionResult.Missing();
    }

    public async Task<TransitionResult> StopAsync(TaskKey task, int attempt, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var row = await StopSql.TakeLeaseAsync(connection, transaction, task, attempt, ct);
        if (row is null)
        {
            return new TransitionResult.Missing();
        }

        var key = TaskSql.KeyOf(task.Value);
        if (row.Was is not { } was)
        {
            return new TransitionResult.NotApplicable(TaskSql.StoredState(key: key, status: row.Current));
        }

        await StopSql.SkipWaitingCommandsAsync(connection, transaction, task, attempt, ct);
        await transaction.CommitAsync(ct);

        return new TransitionResult.Applied(From: TaskSql.StoredState(key: key, status: was), To: TaskState.NeedsHuman);
    }

    private static async Task MoveAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Lease lease, TaskState from, TaskState to, string? reason,
        CancellationToken ct)
    {
        var updated = await connection.ExecuteAsync(
            """
            update tasks
            set status = @to, status_reason = @reason, state_since = now(), updated_at = now(),
                lease_owner = case when @keepLease then lease_owner end,
                lease_expires_at = case when @keepLease then lease_expires_at end
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = @from
            """,
            new
            {
                taskId = lease.TaskKey,
                attempt = lease.Attempt,
                owner = lease.Holder,
                from = TaskStateNames.Name(from),
                to = TaskStateNames.Name(to),
                reason,
                keepLease = to.IsLeased,
            },
            transaction,
            ct);
        if (updated == 0)
        {
            throw new LeaseLostException(lease);
        }
    }

    private async Task<TaskState?> StateOfAsync(TaskId task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(
            """select status from tasks where slug = @slug""", new { slug = task.Value }, transaction: null, ct);
        return status is null ? null : TaskSql.StoredState(key: task.Value, status: status);
    }
}
