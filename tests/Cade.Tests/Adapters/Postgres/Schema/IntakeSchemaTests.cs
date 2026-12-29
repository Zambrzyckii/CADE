using System.Globalization;
using Dapper;
using Npgsql;

namespace Cade.Tests.Adapters.Postgres.Schema;

[Trait("Category", "Postgres")]
public sealed class IntakeSchemaTests : IAsyncLifetime
{
    private const string Payload = "{}";

    private PostgresTestDatabase _database = null!;

    public async ValueTask InitializeAsync() => _database = await PostgresTestDatabase.CreateAsync();

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<T?> Scalar<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<T>(sql, parameters);
    }

    private async Task Execute(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<string> SqlStateOfAsync(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        var error = await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync(sql, parameters));
        return error.SqlState;
    }

    private Task<long> InsertTask(string slug) => Scalar<long>(
        """
        insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec)
        values ('github_issue', @slug, @slug, 'chore', 'test/sample', 'main', 'A', 'spec')
        returning id
        """,
        new { slug });

    private Task<long> InsertIssue(string repo, int number, long? taskId = null) => Scalar<long>(
        "insert into issues (repo, number, task_id) values (@repo, @number, @taskId) returning id",
        new { repo, number, taskId });

    private static string InsertAction(
        string taskId, string attempt, string issueId, string type = "post_comment", string key = "k1",
        string itemRepo = "null", string itemNumber = "null") =>
        $"""
        insert into outbox_actions (task_id, attempt, issue_id, item_repo, item_number, seq, type, idempotency_key, payload)
        values ({taskId}, {attempt}, {issueId}, {itemRepo}, {itemNumber}, 1, '{type}', '{key}', '{Payload}'::jsonb)
        """;

    [Fact]
    public async Task Issue_links_to_at_most_one_task()
    {
        var task = await InsertTask("sample");
        await InsertIssue("test/sample", 5, task);

        Assert.Equal(
            "23505",
            await SqlStateOfAsync("insert into issues (repo, number, task_id) values ('test/sample', 6, @task)", new { task }));
    }

    [Fact]
    public async Task Action_belongs_to_exactly_one_task_or_issue()
    {
        var task = (await InsertTask("sample")).ToString(CultureInfo.InvariantCulture);
        var issue = (await InsertIssue("test/sample", 5)).ToString(CultureInfo.InvariantCulture);

        Assert.Equal("23514", await SqlStateOfAsync(InsertAction("null", "null", "null")));
        Assert.Equal("23514", await SqlStateOfAsync(InsertAction(task, "1", issue)));
        Assert.Equal("23514", await SqlStateOfAsync(InsertAction(task, "null", "null")));
        var itemAndTask = InsertAction(task, "1", "null", itemRepo: "'test/sample'", itemNumber: "7");
        Assert.Equal("23514", await SqlStateOfAsync(itemAndTask));
        Assert.Equal("23514", await SqlStateOfAsync(InsertAction("null", "null", "null", itemRepo: "'test/sample'")));
        await Execute(InsertAction(task, "1", "null", key: "k-task"));
        await Execute(InsertAction("null", "null", issue, key: "k-issue"));
        await Execute(InsertAction("null", "null", "null", key: "k-item", itemRepo: "'test/sample'", itemNumber: "7"));
        Assert.Equal(3, await Scalar<long>("select count(*) from outbox_actions"));
    }

    [Fact]
    public async Task Remove_labels_type_is_accepted()
    {
        var issue = (await InsertIssue("test/sample", 5)).ToString(CultureInfo.InvariantCulture);

        await Execute(InsertAction("null", "null", issue, type: "remove_labels"));

        Assert.Equal("remove_labels", await Scalar<string>("select type from outbox_actions"));
        Assert.Equal(
            "23514", await SqlStateOfAsync(InsertAction("null", "null", issue, type: "delete_branch", key: "k2")));
    }
}
