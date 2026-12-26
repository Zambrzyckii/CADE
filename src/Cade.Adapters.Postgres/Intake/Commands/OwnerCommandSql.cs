using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake.Commands;
using Cade.Application.Queue;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Intake.Commands;

internal static class OwnerCommandSql
{
    private const string SplitApprovedReason = "split approved";

    internal static Task<int> RecordAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, OwnerCommand command, CancellationToken ct) =>
        connection.ExecuteAsync(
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

    internal static Task<CommandTargetRow> LockTargetAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, OwnerCommand command, CancellationToken ct) =>
        connection.QuerySingleAsync<CommandTargetRow>(
            """
            select status, attempt, merge_state,
                exists (select 1 from decisions d
                        where d.task_id = tasks.id and d.action = @approveSplit and d.decision is null) as open_split
            from tasks where id = @taskId for no key update
            """,
            new { taskId = command.TaskKey, approveSplit = DecisionNames.ApproveSplitAction },
            transaction,
            ct);

    internal static bool Fits(OwnerCommandKind kind, TaskState state, CommandTargetRow task) => kind switch
    {
        OwnerCommandKind.Answer => state == TaskState.AwaitingAnswer,
        OwnerCommandKind.Retry => state == TaskState.NeedsHuman,
        OwnerCommandKind.Fix => FitsFix(state, task),
        OwnerCommandKind.Approve or OwnerCommandKind.Reject => state == TaskState.AwaitingDecision && task.OpenSplit,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static bool FitsFix(TaskState state, CommandTargetRow task) =>
        state == TaskState.Delivered && task.MergeState == PullRequestStateNames.Name(PullRequestState.Open);

    internal static async Task DecideSplitAsync(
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

    internal static async Task CloseApprovedAsync(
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

    internal static async Task QueueAsync(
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

    private static bool AsksForChange(OwnerCommand command) => command.Kind switch
    {
        OwnerCommandKind.Fix or OwnerCommandKind.Reject => true,
        OwnerCommandKind.Retry => command.Text.Length > 0,
        _ => false,
    };
}
