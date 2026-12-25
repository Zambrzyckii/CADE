using Cade.Adapters.Postgres.Connection;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Queue.Enqueueing;

internal static class EnqueueSql
{
    private const string SlugConstraint = "tasks_slug_key";

    internal static async Task<long?> InsertTaskAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, NewTask task, CancellationToken ct)
    {
        var spec = task.Spec;
        var externalId = task.ExternalId;
        try
        {
            return await connection.QuerySingleOrDefaultAsync<long?>(
                """
                insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, priority, labels)
                values (@source, @externalId, @slug, @kind, @repo, @baseBranch, @title, @spec, @priority, @labels)
                on conflict (source, external_id) do nothing
                returning id
                """,
                new
                {
                    source = TaskSourceNames.Name(task.Source),
                    externalId,
                    slug = spec.Id.Value,
                    kind = TaskKindNames.Name(spec.Kind),
                    repo = task.Repository.ToString(),
                    baseBranch = task.BaseBranch.Value,
                    title = spec.Title.Value,
                    spec = spec.Body,
                    priority = task.Priority,
                    labels = task.Labels.ToArray(),
                },
                transaction,
                ct);
        }
        catch (PostgresException error)
            when (error.SqlState == PostgresErrorCodes.UniqueViolation && error.ConstraintName == SlugConstraint)
        {
            throw new InvalidInputException($"Task {spec.Id} already exists for another issue or file.");
        }
    }

    internal static async Task<EnqueueResult> ExistingAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, NewTask task, CancellationToken ct)
    {
        var externalId = task.ExternalId;
        var existing = await connection.QuerySingleAsync<StateRow>(
            """select id, status from tasks where source = @source and external_id = @externalId""",
            new { source = TaskSourceNames.Name(task.Source), externalId },
            transaction,
            ct);
        return new EnqueueResult(
            new TaskKey(existing.Id), false, TaskSql.StoredState(key: TaskSql.KeyOf(existing.Id), status: existing.Status));
    }

    internal static async Task LinkAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, long id, TaskSpec spec, CancellationToken ct)
    {
        var slugs = spec.DependsOn.Select(d => d.Value).Concat(spec.Parent is null ? [] : [spec.Parent.Value]).ToArray();
        var known = (await connection.QueryAsync<LinkedRow>(
            """select id, slug, kind from tasks where slug = any(@slugs)""", new { slugs }, transaction, ct))
            .ToDictionary(row => row.Slug);

        foreach (var dependency in spec.DependsOn.Where(d => !known.ContainsKey(d.Value)))
        {
            throw new InvalidInputException($"Task {spec.Id} depends on unknown task {dependency}.");
        }

        if (spec.Parent is { } parent && !known.ContainsKey(parent.Value))
        {
            throw new InvalidInputException($"Task {spec.Id} has unknown parent {parent}.");
        }

        var dependsOnSpec = spec.DependsOn.Any(d => StoredKind(key: d.Value, kind: known[d.Value].Kind) == TaskKind.Spec);
        if (spec.Kind == TaskKind.Feature && !dependsOnSpec)
        {
            throw new InvalidInputException($"Task {spec.Id} is a feature and must depend on a spec task.");
        }

        if (spec.Parent is { } linked)
        {
            await connection.ExecuteAsync(
                """update tasks set parent_id = @parentId where id = @id""",
                new { parentId = known[linked.Value].Id, id },
                transaction,
                ct);
        }

        foreach (var dependency in spec.DependsOn)
        {
            await connection.ExecuteAsync(
                """insert into task_dependencies (task_id, depends_on_id) values (@id, @dependsOnId)""",
                new { id, dependsOnId = known[dependency.Value].Id },
                transaction,
                ct);
        }
    }

    private static TaskKind StoredKind(string key, string kind) =>
        TaskKindNames.TryParse(kind, out var parsed)
            ? parsed
            : throw TaskSql.Unknown(table: TaskSql.TasksTable, key: key, column: "kind", value: kind);

    internal static async Task LinkIssueAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, long id, NewTask task, CancellationToken ct)
    {
        var issueRepo = TaskSql.LowercaseRepository(task.Repository);
        var linked = await connection.ExecuteAsync(
            """
            insert into issues (repo, number, task_id) values (@repo, @number, @taskId)
            on conflict (repo, number) do update set task_id = excluded.task_id where issues.task_id is null
            """,
            new { repo = issueRepo, number = task.IssueNumber, taskId = id },
            transaction,
            ct);
        if (linked == 0)
        {
            throw new InvalidInputException($"Issue {issueRepo}#{task.IssueNumber} already belongs to another task.");
        }
    }
}
