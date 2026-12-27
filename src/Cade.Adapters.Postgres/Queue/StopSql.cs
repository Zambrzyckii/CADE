using Cade.Adapters.Postgres.Connection;
using Cade.Application.Queue.Leases;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Queue;

internal static class StopSql
{
    private static readonly string NeedsHumanName = TaskStateNames.Name(TaskState.NeedsHuman);
    private static readonly string[] StoppableNames = [.. OwnerStop.States.Select(TaskStateNames.Name)];

    internal static Task<StopRow?> TakeLeaseAsync(
        NpgsqlConnection connection, TaskKey task, int attempt, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<StopRow>(
            """
            with before as (
                select id, status, attempt from tasks where id = @task for update
            ), stopped as (
                update tasks t
                set status = @needsHuman, status_reason = @reason, lease_owner = null, lease_expires_at = null,
                    state_since = now(), updated_at = now()
                from before b
                where t.id = b.id and b.attempt = @attempt and b.status = any(@stoppable)
                returning b.status as was
            )
            select b.status as current, (select was from stopped) as was from before b
            """,
            new { task, attempt, reason = OwnerStop.Reason, needsHuman = NeedsHumanName, stoppable = StoppableNames },
            transaction: null,
            ct);
}
