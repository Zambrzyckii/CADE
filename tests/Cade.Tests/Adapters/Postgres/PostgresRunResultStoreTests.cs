using Cade.Adapters.Postgres;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Dapper;

namespace Cade.Tests.Adapters.Postgres;

[Trait("Category", "Postgres")]
public sealed class PostgresRunResultStoreTests : IAsyncLifetime
{
    private static readonly RunId Run = SampleRun.Identity().Run;
    private static readonly CommitId Commit = CommitId.Parse("c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1");

    private PostgresTestDatabase _database = null!;
    private PostgresRunResultStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _store = new PostgresRunResultStore(_database.DataSource);
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec)
            values ('file', 't1', 't1', 'chore', 'acme/widgets', 'main', 'Fix login page', 'spec');

            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                claude_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
            select @id, id, 0, 'review', 'main', 'a1', false, 'h1', false, '2.1.340', 'm', 'i', 'docker', 0, now(), 0, 'reviewed', 'p'
            from tasks where slug = 't1'
            """,
            new { id = Run.Value },
            cancellationToken: Ct));
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static VerificationReport FailedReport() => new(
        null,
        [new RungResult("Verification", RungStatus.Failed, "failed: tests (exit 1)", "### tests\nboom", [])]);

    private static ReviewVerdict Verdict(MergeRecommendation recommendation = MergeRecommendation.MergeAsIs) =>
        ReviewVerdict.Create(ReviewDecision.Approve, [], recommendation, []);

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<T>(new CommandDefinition(sql, new { id = Run.Value }, cancellationToken: Ct));
    }

    [Fact]
    public async Task Verification_report_is_stored_on_the_verified_run()
    {
        await _store.SaveVerificationAsync(Run, FailedReport(), Ct);

        Assert.Equal("failed", await ScalarAsync<string>("select result->'verification'->'rungs'->0->>'status' from runs where id = @id"));
        Assert.True(await ScalarAsync<bool>("select result->>'verifiedAt' is not null from runs where id = @id"));
    }

    [Fact]
    public async Task Verdict_is_stored_with_the_database_time()
    {
        await _store.SaveVerdictAsync(Run, Commit, Verdict(), Ct);

        Assert.Equal("merge_as_is", await ScalarAsync<string>("select result->'verdict'->>'recommendation' from runs where id = @id"));
        Assert.Equal(Commit.Value, await ScalarAsync<string>("select result->>'commit' from runs where id = @id"));
        Assert.True(await ScalarAsync<bool>(
            "select abs(extract(epoch from now() - (result->>'recordedAt')::timestamptz)) < 5 from runs where id = @id"));
    }

    [Fact]
    public async Task Verdict_keeps_an_earlier_verification_of_the_same_row()
    {
        await _store.SaveVerificationAsync(Run, FailedReport(), Ct);

        await _store.SaveVerdictAsync(Run, Commit, Verdict(MergeRecommendation.NeedsOwner), Ct);

        Assert.Equal("failed", await ScalarAsync<string>("select result->'verification'->'rungs'->0->>'status' from runs where id = @id"));
        Assert.Equal("needs_owner", await ScalarAsync<string>("select result->'verdict'->>'recommendation' from runs where id = @id"));
    }

    [Fact]
    public async Task Missing_run_throws()
    {
        var other = RunId.For(SampleRun.Identity().Task, new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero));

        var verification = await Assert.ThrowsAsync<InvalidOperationException>(() => _store.SaveVerificationAsync(other, FailedReport(), Ct));
        var verdict = await Assert.ThrowsAsync<InvalidOperationException>(() => _store.SaveVerdictAsync(other, Commit, Verdict(), Ct));

        Assert.Equal($"No run {other.Value} exists.", verification.Message);
        Assert.Equal($"No run {other.Value} exists.", verdict.Message);
    }

    [Fact]
    public async Task Report_with_a_NUL_character_is_stored_with_a_replacement()
    {
        var report = new VerificationReport(null, [new RungResult("Verification", RungStatus.Failed, "failed", "### tests\nbo\0om", [])]);

        await _store.SaveVerificationAsync(Run, report, Ct);

        Assert.Equal("### tests\nbo\uFFFDom", await ScalarAsync<string>("select result->'verification'->'rungs'->0->>'details' from runs where id = @id"));
    }
}
