using Cade.Adapters.Postgres.Runs;
using Cade.Application.Verification;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Runs;

[Trait("Category", "Postgres")]
public sealed class PostgresRunEvidenceStoreTests : IAsyncLifetime
{
    private static readonly RunId Run = SampleRun.Identity().Run;
    private static readonly CommitId Commit = CommitId.Parse("c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1c1");

    private PostgresTestDatabase _database = null!;
    private PostgresRunEvidenceStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _store = new PostgresRunEvidenceStore(_database.DataSource);
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec)
            values ('file', 't1', 't1', 'chore', 'acme/widgets', 'main', 'Fix login page', 'spec');

            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
            select @id, id, 0, 'review', 'main', 'a1', false, 'h1', false, 'Claude Code', '2.1.340', 'm', 'i', 'docker', 0,
                now(), 0, 'reviewed', 'p'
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
        ReviewVerdict.Create(ReviewApproval.Approve, [], recommendation, []);

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<T>(new CommandDefinition(sql, new { id = Run.Value }, cancellationToken: Ct));
    }

    [Fact]
    public async Task Verification_report_is_stored_on_the_verified_run()
    {
        await _store.SaveVerificationAsync(Run, FailedReport(), Ct);

        Assert.Equal(
            "failed", await ScalarAsync<string>("select result->'verification'->'rungs'->0->>'status' from runs where id = @id"));
        Assert.True(await ScalarAsync<bool>("select result->>'verifiedAt' is not null from runs where id = @id"));
    }

    [Fact]
    public async Task Verdict_is_stored_with_the_database_time()
    {
        await _store.SaveVerdictAsync(Run, Commit, Verdict(), Ct);

        Assert.Equal(
            "merge_as_is", await ScalarAsync<string>("select result->'verdict'->>'recommendation' from runs where id = @id"));
        Assert.Equal(Commit.Value, await ScalarAsync<string>("select result->>'commit' from runs where id = @id"));
        Assert.True(await ScalarAsync<bool>(
            "select abs(extract(epoch from now() - (result->>'recordedAt')::timestamptz)) < 5 from runs where id = @id"));
    }

    [Fact]
    public async Task Question_is_stored_with_the_database_time()
    {
        await _store.SaveQuestionAsync(Run, "Which branch should the fix target?\0", Ct);

        Assert.Equal(
            "Which branch should the fix target?\uFFFD",
            await ScalarAsync<string>("select result->>'question' from runs where id = @id"));
        Assert.True(await ScalarAsync<bool>(
            "select abs(extract(epoch from now() - (result->>'askedAt')::timestamptz)) < 5 from runs where id = @id"));
    }

    [Fact]
    public async Task Question_keeps_an_earlier_verification_and_a_missing_run_throws()
    {
        await _store.SaveVerificationAsync(Run, FailedReport(), Ct);
        await _store.SaveQuestionAsync(Run, "Why?", Ct);
        var other = RunId.For(SampleRun.Identity().Task, new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _store.SaveQuestionAsync(other, "Why?", Ct));

        Assert.Equal(
            "failed", await ScalarAsync<string>("select result->'verification'->'rungs'->0->>'status' from runs where id = @id"));
        Assert.Equal($"No run {other.Value} exists.", error.Message);
    }

    [Fact]
    public async Task Verdict_keeps_an_earlier_verification_of_the_same_row()
    {
        await _store.SaveVerificationAsync(Run, FailedReport(), Ct);

        await _store.SaveVerdictAsync(Run, Commit, Verdict(MergeRecommendation.NeedsOwner), Ct);

        Assert.Equal(
            "failed", await ScalarAsync<string>("select result->'verification'->'rungs'->0->>'status' from runs where id = @id"));
        Assert.Equal(
            "needs_owner", await ScalarAsync<string>("select result->'verdict'->>'recommendation' from runs where id = @id"));
    }

    [Fact]
    public async Task Missing_run_throws()
    {
        var other = RunId.For(SampleRun.Identity().Task, new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero));

        var verification = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _store.SaveVerificationAsync(other, FailedReport(), Ct));
        var verdict = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _store.SaveVerdictAsync(other, Commit, Verdict(), Ct));

        Assert.Equal($"No run {other.Value} exists.", verification.Message);
        Assert.Equal($"No run {other.Value} exists.", verdict.Message);
    }

    [Fact]
    public async Task Report_with_a_NUL_character_is_stored_with_a_replacement()
    {
        var report = new VerificationReport(
            null, [new RungResult("Verification", RungStatus.Failed, "failed", "### tests\nbo\0om", [])]);

        await _store.SaveVerificationAsync(Run, report, Ct);

        Assert.Equal(
            "### tests\nbo\uFFFDom",
            await ScalarAsync<string>("select result->'verification'->'rungs'->0->>'details' from runs where id = @id"));
    }

    private async Task<long> TaskIdAsync() => await ScalarAsync<long>("select id from tasks where slug = 't1'");

    private async Task InsertRunAsync(string id, string kind, int attempt, string startedAt, string? result = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path,
                result)
            select @id, id, @attempt, @kind, 'main', 'a1', false, 'h1', false, 'Claude Code', '2.1.340', 'm', 'i', 'docker', 0,
                @startedAt::timestamptz, 0, 'committed', 'p', @result::jsonb
            from tasks where slug = 't1'
            """,
            new { id, kind, attempt, startedAt, result },
            cancellationToken: Ct));
    }

    private async Task SetStartedAtAsync(RunId run, string startedAt)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "update runs set started_at = @startedAt::timestamptz where id = @id",
            new { id = run.Value, startedAt },
            cancellationToken: Ct));
    }

    [Fact]
    public async Task Attempt_evidence_reads_the_latest_report_verdict_and_question()
    {
        await SetStartedAtAsync(Run, "2026-12-14 10:00:00+00");
        await _store.SaveVerdictAsync(Run, Commit, Verdict(MergeRecommendation.NeedsOwner), Ct);
        await InsertRunAsync(
            "t1-20261214090000", "implement", 0, "2026-12-14 09:00:00+00",
            """{"question":"Which database?","verification":{"verifierRun":null,"passed":false,"rungs":[{"rung":"Verification","status":"failed","summary":"old","details":"old details","fired":[]}]}}""");
        await InsertRunAsync(
            "t1-20261214090000-fix-1", "fix", 0, "2026-12-14 11:00:00+00",
            """{"verification":{"verifierRun":"t1-20261214090000-verify-2","passed":false,"rungs":[{"rung":"Verification","status":"failed","summary":"new","details":"new details","fired":[]}]}}""");
        await InsertRunAsync("t1-20261214120000", "implement", 1, "2026-12-14 12:00:00+00");

        var evidence = await _store.ReadAttemptAsync(new TaskKey(await TaskIdAsync()), 0, Ct);

        Assert.Equal(["t1-20261214090000", Run.Value, "t1-20261214090000-fix-1"], evidence.RunIds.Select(id => id.Value));
        var rung = Assert.Single(evidence.Verification!.Rungs);
        Assert.Equal("new", rung.Summary);
        Assert.Equal("new details", rung.Details);
        Assert.Equal("t1-20261214090000-verify-2", evidence.Verification.VerifierRun!.Value);
        Assert.Equal(MergeRecommendation.NeedsOwner, evidence.Verdict!.Recommendation);
        Assert.Equal("Which database?", evidence.Question);
    }

    [Fact]
    public async Task Attempt_without_runs_has_empty_evidence()
    {
        var evidence = await _store.ReadAttemptAsync(new TaskKey(await TaskIdAsync()), 7, Ct);

        Assert.Empty(evidence.RunIds);
        Assert.Null(evidence.Verification);
        Assert.Null(evidence.Verdict);
        Assert.Null(evidence.Question);
    }

    [Fact]
    public async Task Attempt_with_runs_but_no_result_has_only_run_ids()
    {
        var evidence = await _store.ReadAttemptAsync(new TaskKey(await TaskIdAsync()), 0, Ct);

        Assert.Equal([Run.Value], evidence.RunIds.Select(id => id.Value));
        Assert.Null(evidence.Verification);
        Assert.Null(evidence.Verdict);
        Assert.Null(evidence.Question);
    }
}
