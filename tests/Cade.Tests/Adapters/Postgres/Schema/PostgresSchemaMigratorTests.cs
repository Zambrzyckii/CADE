using Cade.Adapters.Postgres.Schema;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Cade.Tests.Adapters.Postgres.Schema;

[Trait("Category", "Postgres")]
public sealed class PostgresSchemaMigratorTests : IAsyncLifetime
{
    private static readonly string[] MigrationsBefore0005 =
        ["0001_initial.sql", "0002_review_outcome.sql", "0003_intake.sql", "0004_retried_at.sql"];

    private PostgresTestDatabase _database = null!;

    public async ValueTask InitializeAsync() => _database = await PostgresTestDatabase.CreateAsync(migrate: false);

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private PostgresSchemaMigrator Migrator() => new(_database.DataSource, NullLogger<PostgresSchemaMigrator>.Instance);

    private async Task<string> SqlStateOfAsync(string sql)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var error = await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync(sql));
        return error.SqlState;
    }

    private async Task MigrateAsync() => await Migrator().MigrateAsync(TestContext.Current.CancellationToken);

    private static string InsertTask(string status = "queued", string? extraColumns = null, string? extraValues = null) =>
        $"""
        insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status{extraColumns})
        values ('file', 'a', 'a', 'chore', 'acme/widgets', 'main', 'A', 'spec', '{status}'{extraValues})
        """;

    private async Task<NpgsqlConnection> OpenAt0004Async()
    {
        var connection = await _database.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await connection.ExecuteAsync(
            "create table schema_migrations (name text primary key, applied_at timestamptz not null default now())");
        foreach (var name in MigrationsBefore0005)
        {
            await connection.ExecuteAsync(EmbeddedMigration(name));
            await connection.ExecuteAsync("insert into schema_migrations (name) values (@name)", new { name });
        }

        return connection;
    }

    private static string EmbeddedMigration(string name)
    {
        using var stream = typeof(PostgresSchemaMigrator).Assembly.GetManifestResourceStream(
                "Cade.Adapters.Postgres.Migrations." + name)
            ?? throw new InvalidOperationException($"The embedded migration '{name}' cannot be read.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public async Task Fresh_database_gets_every_migration()
    {
        var applied = await Migrator().MigrateAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                .. MigrationsBefore0005, "0005_names_and_outcomes.sql", "0006_stage_2_day.sql", "0007_stage_2_night.sql",
                "0008_outbox_traceparent.sql", "0009_spans.sql", "0010_post_command.sql", "0011_agent_document.sql",
                "0012_repository_copy.sql", "0013_item_actions.sql", "0014_role_settings.sql",
            ],
            applied);
        await using var connection = await _database.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var tables = (await connection.QueryAsync<string>(
            "select table_name from information_schema.tables where table_schema = 'public' order by table_name")).ToList();
        Assert.Equal(
            ["decisions", "findings", "issues", "jobs", "outbox_actions", "owner_commands", "repository_copies",
                "repository_items", "repository_labels", "review_rounds", "role_defaults", "role_settings", "runs",
                "schema_migrations", "spans", "task_dependencies", "tasks"],
            tables);
    }

    [Fact]
    public async Task Second_run_applies_nothing()
    {
        await MigrateAsync();

        var applied = await Migrator().MigrateAsync(TestContext.Current.CancellationToken);

        Assert.Empty(applied);
    }

    [Fact]
    public async Task Concurrent_runs_apply_each_migration_once()
    {
        var results = await Task.WhenAll(
            Migrator().MigrateAsync(TestContext.Current.CancellationToken),
            Migrator().MigrateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            [
                .. MigrationsBefore0005, "0005_names_and_outcomes.sql", "0006_stage_2_day.sql", "0007_stage_2_night.sql",
                "0008_outbox_traceparent.sql", "0009_spans.sql", "0010_post_command.sql", "0011_agent_document.sql",
                "0012_repository_copy.sql", "0013_item_actions.sql", "0014_role_settings.sql",
            ],
            results.SelectMany(applied => applied).ToList());
    }

    [Fact]
    public async Task Unknown_task_status_is_rejected()
    {
        await MigrateAsync();

        Assert.Equal("23514", await SqlStateOfAsync(InsertTask(status: "bogus")));
    }

    [Fact]
    public async Task Lease_columns_are_set_together()
    {
        await MigrateAsync();

        Assert.Equal("23514", await SqlStateOfAsync(InsertTask(extraColumns: ", lease_owner", extraValues: ", 'w1'")));
    }

    [Fact]
    public async Task Task_cannot_depend_on_itself()
    {
        await MigrateAsync();
        await using var connection = await _database.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var id = await connection.ExecuteScalarAsync<long>(InsertTask() + " returning id");

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => connection.ExecuteAsync(
                "insert into task_dependencies (task_id, depends_on_id) values (@id, @id)", new { id }));

        Assert.Equal("23514", error.SqlState);
    }

    [Fact]
    public async Task Verdict_before_the_proposal_is_rejected()
    {
        await MigrateAsync();
        await using var connection = await _database.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var id = await connection.ExecuteScalarAsync<long>(InsertTask() + " returning id");

        var error = await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync(
            """
            insert into decisions (task_id, action, category, proposal, proposed_at, decision, decided_at)
            values (@id, 'merge', 'docs', 'merge_as_is', now(), 'merged_as_is', now() - interval '1 minute')
            """,
            new { id }));

        Assert.Equal("23514", error.SqlState);
    }

    [Fact]
    public async Task Migration_0005_applies_on_a_0004_database()
    {
        await using var connection = await OpenAt0004Async();
        var taskId = await connection.ExecuteScalarAsync<long>(InsertTask() + " returning id");
        await connection.ExecuteAsync(
            """
            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                claude_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path, result)
            values ('review-run', @taskId, 1, 'review', 'main', 'a1', false, 'h1', false, '2.1.340', 'm', 'i', 'docker', 0,
                now(), 0, 'reviewed', 'p', '{ "commit": "c0ffee" }'::jsonb)
            """,
            new { taskId });
        var decided = await connection.ExecuteScalarAsync<long>(
            """
            insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at, verdict, decided_at)
            values (@taskId, 'merge', 'code', 'merge_as_is', 'review-run', now() - interval '1 day', 'merged_as_is', now())
            returning id
            """,
            new { taskId });
        var open = await connection.ExecuteScalarAsync<long>(
            """
            insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at)
            values (@taskId, 'merge', 'code', 'needs_owner', 'review-run', now())
            returning id
            """,
            new { taskId });

        var applied = await Migrator().MigrateAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                "0005_names_and_outcomes.sql", "0006_stage_2_day.sql", "0007_stage_2_night.sql",
                "0008_outbox_traceparent.sql", "0009_spans.sql", "0010_post_command.sql", "0011_agent_document.sql",
                "0012_repository_copy.sql", "0013_item_actions.sql", "0014_role_settings.sql",
            ],
            applied);
        Assert.Equal("Claude Code", await connection.ExecuteScalarAsync<string>("select agent_cli from runs"));
        Assert.Equal("2.1.340", await connection.ExecuteScalarAsync<string>("select agent_version from runs"));
        Assert.Equal(
            "c0ffee",
            await connection.ExecuteScalarAsync<string>("select reviewed_sha from decisions where id = @open", new { open }));
        Assert.Null(await connection.ExecuteScalarAsync<string>(
            "select reviewed_sha from decisions where id = @decided", new { decided }));
        Assert.Equal(
            "merged_as_is",
            await connection.ExecuteScalarAsync<string>("select decision from decisions where id = @decided", new { decided }));
        var error = await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync(
            "insert into decisions (task_id, action, category) values (@taskId, 'merge', 'code')", new { taskId }));
        Assert.Equal("23505", error.SqlState);
        Assert.Equal("decisions_open", error.ConstraintName);
    }

    [Fact]
    public async Task Migration_0005_refuses_an_action_it_would_drop()
    {
        await using var connection = await OpenAt0004Async();
        var taskId = await connection.ExecuteScalarAsync<long>(InsertTask() + " returning id");
        await connection.ExecuteAsync(
            "insert into decisions (task_id, action, category) values (@taskId, 'approve_split', 'code')", new { taskId });

        var error = await Assert.ThrowsAsync<PostgresException>(() => MigrateAsync());

        Assert.Equal("migration 0005: decisions holds an action other than merge", error.MessageText);
        Assert.Equal(
            MigrationsBefore0005, await connection.QueryAsync<string>("select name from schema_migrations order by name"));
    }
}
