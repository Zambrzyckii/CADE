using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Panel;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Tasks;

internal static class ActiveTaskRowSql
{
    private static readonly string[] ActiveNames =
        [.. TaskStates.Leased.Append(TaskState.Queued).Append(TaskState.Delivering).Select(TaskStateNames.Name)];

    internal static Task<IEnumerable<ActiveSelectRow>> ListAsync(NpgsqlConnection connection, CancellationToken ct) =>
        connection.QueryAsync<ActiveSelectRow>(
            """
            select t.id, t.slug, t.repo, t.title, i.number as issue, t.kind, t.status, t.attempt, t.state_since,
                coalesce(t.lease_expires_at > now(), false) as has_live_lease
            from tasks t left join issues i on i.task_id = t.id
            where t.status = any(@states)
            order by t.state_since, t.id
            """,
            new { states = ActiveNames },
            transaction: null,
            ct);

    internal static ActiveTaskRow ToActiveTask(ActiveSelectRow row) => new(
        Key: new TaskKey(row.Id),
        Id: TaskSql.StoredSlug(row.Slug),
        Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
        Title: row.Title,
        Issue: row.Issue is { } issue ? new IssueNumber(issue) : null,
        Kind: Word<TaskKind>(
            TaskKindNames.TryParse, table: TaskSql.TasksTable, key: row.Slug, column: "kind", value: row.Kind),
        State: TaskSql.StoredState(key: row.Slug, status: row.Status),
        Attempt: row.Attempt,
        StateSince: TaskSql.ToUtc(row.StateSince),
        HasLiveLease: row.HasLiveLease);
}
