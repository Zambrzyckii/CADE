using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Panel;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Tasks;
using Npgsql;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Runs;

internal static class RunRowSql
{
    private const string RunSelect =
        """
        select r.id, r.kind, r.task_id, r.job_id, r.attempt, r.model, r.started_at, r.duration_ms, r.outcome, r.error,
            r.total_cost_usd, r.num_turns, r.tool_calls, r.record_path, t.slug, t.title, i.number as issue,
            coalesce(t.repo, j.repo) as repo, (r.result->'verification')::text as verification,
            r.result->>'verifiedAt' as verified_at, (r.result->'verdict')::text as verdict, r.result->>'question' as question,
            r.result->>'askedAt' as asked_at, r.result->'split' is not null as has_split, r.document
        from runs r
        left join tasks t on t.id = r.task_id
        left join issues i on i.task_id = t.id
        left join jobs j on j.id = r.job_id
        """;

    internal static Task<IEnumerable<RunSelectRow>> SinceAsync(
        NpgsqlConnection connection, DateTimeOffset since, CancellationToken ct) =>
        connection.QueryAsync<RunSelectRow>(
            RunSelect + " where r.started_at >= @since order by r.started_at desc, r.id desc",
            new { since = since.ToUniversalTime() },
            transaction: null,
            ct);

    internal static Task<IEnumerable<RunSelectRow>> OfJobsAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, long[] ids, CancellationToken ct) =>
        connection.QueryAsync<RunSelectRow>(
            RunSelect + " where r.job_id = any(@ids) order by r.started_at, r.id",
            new { ids },
            snapshot,
            ct);

    internal static Task<IEnumerable<RunSelectRow>> OfTaskAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, TaskKey task, CancellationToken ct) =>
        connection.QueryAsync<RunSelectRow>(
            RunSelect + " where r.task_id = @taskId order by r.started_at, r.id", new { taskId = task }, snapshot, ct);

    internal static Task<RunSelectRow?> FindAsync(NpgsqlConnection connection, RunId run, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<RunSelectRow>(
            RunSelect + " where r.id = @run", new { run = run.Value }, transaction: null, ct);

    internal static Task<IEnumerable<string>> EndedAmongAsync(
        NpgsqlConnection connection, IReadOnlyCollection<RunId> runs, CancellationToken ct) =>
        connection.QueryAsync<string>(
            """select id from runs where id = any(@ids)""",
            new { ids = runs.Select(run => run.Value).ToArray() },
            transaction: null,
            ct);

    internal static RunRow ToRun(RunSelectRow row) => new(
        Id: RunEvidenceCodec.ReadRunId(row.Id),
        Kind: Word<RunKind>(RunKindNames.TryParse, table: RunsTable, key: row.Id, column: "kind", value: row.Kind),
        Task: row.TaskId is { } task ? new TaskKey(task) : null,
        TaskId: row.Slug is { } slug ? TaskSql.StoredSlug(slug) : null,
        TaskTitle: row.Title,
        Issue: row.Issue is { } issue ? new IssueNumber(issue) : null,
        Repository: RepositoryOf(row),
        Attempt: row.Attempt,
        Job: row.JobId is { } job ? new JobKey(job) : null,
        Model: row.Model,
        StartedAt: TaskSql.ToUtc(row.StartedAt),
        Duration: TimeSpan.FromMilliseconds(row.DurationMs),
        Outcome: Word<RunOutcome>(
            RunOutcomeNames.TryParse, table: RunsTable, key: row.Id, column: "outcome", value: row.Outcome),
        Error: row.Error,
        CostUsd: row.TotalCostUsd,
        Turns: row.NumTurns,
        ToolCalls: row.ToolCalls,
        RecordPath: row.RecordPath,
        Verification: row.Verification is { } report ? RunEvidenceCodec.ReadVerification(run: row.Id, json: report) : null,
        VerifiedAt: StoredTime(run: row.Id, member: "verifiedAt", text: row.VerifiedAt),
        Verdict: row.Verdict is { } verdict ? RunEvidenceCodec.ReadVerdict(run: row.Id, json: verdict) : null,
        Question: row.Question,
        AskedAt: StoredTime(run: row.Id, member: "askedAt", text: row.AskedAt),
        HasSplit: row.HasSplit,
        Document: row.Document is { } ended
            ? Word<AgentDocumentOutcome>(
                AgentDocumentOutcomeNames.TryParse, table: RunsTable, key: row.Id, column: "document", value: ended)
            : null);

    internal static RepositoryId JobRepository(JobKey job, string repository) =>
        Stored(table: JobsTable, key: job.ToString(), column: "repo", parse: () => RepositoryId.Parse(repository));

    private static RepositoryId? RepositoryOf(RunSelectRow row) => row switch
    {
        { Slug: { } slug, Repo: { } repository } => TaskSql.Stored(
            key: slug, column: "repo", parse: () => RepositoryId.Parse(repository)),
        { JobId: { } job, Repo: { } repository } => JobRepository(new JobKey(job), repository),
        _ => null,
    };
}
