using Cade.Adapters.Postgres;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Cade.Tests.Adapters.Postgres;

[Trait("Category", "Postgres")]
public sealed class PostgresSchemaMigratorTests : IAsyncLifetime
{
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

    [Fact]
    public async Task Fresh_database_gets_every_migration()
    {
        var applied = await Migrator().MigrateAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["0001_initial.sql", "0002_review_outcome.sql", "0003_intake.sql", "0004_retried_at.sql"], applied);
        await using var connection = await _database.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var tables = (await connection.QueryAsync<string>(
            "select table_name from information_schema.tables where table_schema = 'public' order by table_name")).ToList();
        Assert.Equal(["decisions", "issues", "outbox_actions", "owner_commands", "runs", "schema_migrations", "task_dependencies", "tasks"], tables);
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

        Assert.Equal(["0001_initial.sql", "0002_review_outcome.sql", "0003_intake.sql", "0004_retried_at.sql"], results.SelectMany(applied => applied).ToList());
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
            () => connection.ExecuteAsync("insert into task_dependencies (task_id, depends_on_id) values (@id, @id)", new { id }));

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
            insert into decisions (task_id, action, category, proposal, proposed_at, verdict, decided_at)
            values (@id, 'merge', 'docs', 'merge_as_is', now(), 'merged_as_is', now() - interval '1 minute')
            """,
            new { id }));

        Assert.Equal("23514", error.SqlState);
    }
}
