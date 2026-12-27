using Cade.Adapters.Postgres.Connection;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Outbox;

internal static class OutboxFailureSql
{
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
        // A command of the owner belongs to no delivery, so its failure parks no task and skips no action that waits.
        if (failure is { Task: { } task, Attempt: { } attempt, Type: not OutboxActionType.PostCommand })
        {
            await ParkTaskAsync(connection, transaction, failure, task, attempt, ct);
        }
    }

    /// <summary>
    /// An epic already waits for the owner when its proposal is posted.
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
}
