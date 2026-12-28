using Cade.Adapters.Local.Runs;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Runs;

[Trait("Category", "Postgres")]
public sealed class PostgresRunRecordStoreTests : IAsyncLifetime
{
    private readonly TempDir _runs = new();

    private PostgresTestDatabase _database = null!;
    private PostgresRunRecordStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _store = new PostgresRunRecordStore(
            new FileRunRecordStore(new RunDirectoryLayout(_runs.Path), TestStorage.Under(_runs.Path)), _database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        _runs.Dispose();
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task EnqueueTaskAsync()
    {
        var queue = new PostgresTaskQueue(_database.DataSource);
        await queue.EnqueueAsync(
            new NewTask(TaskSource.File, "t1", SampleRun.Task(), RepositoryId.Parse("acme/widgets"), BranchName.Parse("main"), 0),
            Ct);
    }

    private async Task MoveTaskToAttemptAsync(int attempt)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(
            new CommandDefinition(
                "update tasks set attempt = @attempt where slug = 't1'", new { attempt }, cancellationToken: Ct));
    }

    private async Task<StoredRunRow> ReadRowAsync()
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<StoredRunRow>(
            new CommandDefinition(
                """
                select r.*, (select id from tasks where slug = 't1') as expected_task_id
                from runs r
                """,
                cancellationToken: Ct));
    }

    [Fact]
    public async Task Saved_record_becomes_a_row_with_every_value()
    {
        await EnqueueTaskAsync();
        var agent = SampleRun.Agent();
        var record = SampleRun.Record(RunOutcome.AgentFailed, "first.", "second") with
        {
            Telemetry = agent with { Finished = agent.Finished! with { TotalCostUsd = 0.054213m } },
        };

        var path = await _store.SaveAsync(record, Ct);

        var row = await ReadRowAsync();
        Assert.Equal("t1-20261210080910", row.Id);
        Assert.Equal(row.ExpectedTaskId, row.TaskId);
        Assert.Equal(0, row.Attempt);
        Assert.Equal("implement", row.Kind);
        Assert.Equal("main", row.BaseBranch);
        Assert.Equal(SampleRun.BaseCommit, row.BaseCommit);
        Assert.Equal("a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1", row.RepoCommit);
        Assert.True(row.RepoDirty);
        Assert.Equal("e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1", row.HarnessTree);
        Assert.False(row.HarnessDirty);
        Assert.Equal("2.1.340", row.AgentVersion);
        Assert.Equal("claude-sonnet-5-5", row.Model);
        Assert.Equal("sha256:abc", row.ImageId);
        Assert.Equal("docker", row.Runtime);
        Assert.Equal("s1", row.SessionId);
        Assert.Equal("success", row.Subtype);
        Assert.False(row.IsError);
        Assert.Equal(7, row.NumTurns);
        Assert.Equal(0.054213m, row.TotalCostUsd);
        Assert.Equal(5, row.ToolCalls);
        Assert.Equal(0, row.ExitCode);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero),
            new DateTimeOffset(DateTime.SpecifyKind(row.StartedAt, DateTimeKind.Utc)));
        Assert.Equal(95_000, row.DurationMs);
        Assert.Equal("agent_failed", row.Outcome);
        Assert.Equal("first. Also second", row.Error);
        Assert.Equal(path, row.RecordPath);
    }

    [Fact]
    public async Task Row_takes_the_attempt_of_its_lease()
    {
        await EnqueueTaskAsync();
        await MoveTaskToAttemptAsync(3);
        var record = SampleRun.Record(RunOutcome.NoChanges) with { Identity = SampleRun.Identity() with { Attempt = 2 } };

        await _store.SaveAsync(record, Ct);

        Assert.Equal(2, (await ReadRowAsync()).Attempt);
    }

    [Fact]
    public async Task Row_without_an_attempt_takes_the_one_of_the_task()
    {
        await EnqueueTaskAsync();
        await MoveTaskToAttemptAsync(3);

        await _store.SaveAsync(SampleRun.Record(RunOutcome.NoChanges), Ct);

        Assert.Equal(3, (await ReadRowAsync()).Attempt);
    }

    [Fact]
    public async Task Record_without_a_base_commit_stores_null()
    {
        await EnqueueTaskAsync();
        var record = SampleRun.Record(RunOutcome.NoChanges) with { Identity = SampleRun.Identity() with { BaseCommit = null } };

        await _store.SaveAsync(record, Ct);

        Assert.Null((await ReadRowAsync()).BaseCommit);
    }

    [Fact]
    public async Task Run_without_a_task_row_throws_after_the_file_is_written()
    {
        var record = SampleRun.Record(RunOutcome.NoChanges);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _store.SaveAsync(record, Ct));

        Assert.Equal($"No task t1 exists for run {record.Identity.Run.Value}.", error.Message);
        Assert.True(File.Exists(Path.Combine(_runs.Path, record.Identity.Run.Value, "record.json")));
    }

    [Fact]
    public async Task Every_stored_outcome_name_is_accepted_by_the_database()
    {
        await EnqueueTaskAsync();
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);

        foreach (var outcome in Enum.GetValues<RunOutcome>())
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    """
                    insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                        agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome,
                        record_path)
                    select @id, id, 0, 'implement', 'main', 'a1', false, 'h1', false, 'Claude Code', '2.1.340', 'm', 'i',
                        'docker', 0, now(), 0, @outcome, 'p'
                    from tasks where slug = 't1'
                    """,
                    new { id = $"run-{outcome}", outcome = RunOutcomeNames.Name(outcome) },
                    cancellationToken: Ct));
        }
    }

    [Fact]
    public async Task Every_document_word_passes_the_check()
    {
        await EnqueueTaskAsync();
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        AgentDocumentOutcome?[] documents = [.. Enum.GetValues<AgentDocumentOutcome>(), null];

        foreach (var (index, document) in documents.Index())
        {
            var run = RunId.For(TaskId.Parse("t1"), DateTimeOffset.UnixEpoch.AddSeconds(index));
            var record = SampleRun.Record();
            record = record with
            {
                Identity = record.Identity with { Run = run },
                Result = record.Result with { Document = document },
            };

            await _store.SaveAsync(record, Ct);

            var stored = await connection.ExecuteScalarAsync<string?>(
                new CommandDefinition("select document from runs where id = @id", new { id = run.Value }, cancellationToken: Ct));
            Assert.Equal(document is { } ended ? AgentDocumentOutcomeNames.Name(ended) : null, stored);
        }
    }
}
