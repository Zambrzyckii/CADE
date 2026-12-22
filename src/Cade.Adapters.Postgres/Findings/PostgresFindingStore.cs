using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Repositories;
using Npgsql;

namespace Cade.Adapters.Postgres.Findings;

internal sealed class PostgresFindingStore(NpgsqlDataSource db) : IFindingStore
{
    private const string FindingsTable = "findings";

    public async Task<IReadOnlyList<FindingKey>> RecordAsync(IReadOnlyList<NewFinding> findings, CancellationToken ct)
    {
        if (findings.Count == 0)
        {
            return [];
        }

        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var keys = new List<FindingKey>();
        foreach (var finding in findings)
        {
            var (source, task, job) = SourceAndOwnerOf(finding);
            var swept = finding as NewFinding.FromSweep;
            keys.Add(new FindingKey(await connection.QuerySingleAsync<long>(
                """
                insert into findings (source, run_id, task_id, job_id, repo, text, path, evidence, category)
                values (@source, @run, @task, @job, @repo, @text, @path, @evidence, @category)
                returning id
                """,
                new
                {
                    source = FindingSourceNames.Name(source),
                    run = finding.Run.Value,
                    task,
                    job,
                    repo = TaskSql.LowercaseRepository(finding.Repository),
                    text = RunEvidenceCodec.Clean(finding.Text),
                    path = RunEvidenceCodec.Clean(finding.Path),
                    evidence = RunEvidenceCodec.Clean(swept?.Evidence),
                    category = swept?.Category,
                },
                transaction,
                ct)));
        }

        await transaction.CommitAsync(ct);
        return keys;
    }

    public async Task<IReadOnlyList<FindingSummary>> UntriagedAsync(RepositoryId repository, int take, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<FindingRow>(
            """
            select id, source, text, path, evidence, category, created_at
            from findings
            where repo = @repo and verdict is null
            order by created_at, id
            limit @take
            """,
            new { repo = TaskSql.LowercaseRepository(repository), take },
            transaction: null,
            ct);
        return [.. rows.Select(ToSummary)];
    }

    public async Task<int> UntriagedCountAsync(RepositoryId repository, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return await connection.QuerySingleAsync<int>(
            """select count(*)::int from findings where repo = @repo and verdict is null""",
            new { repo = TaskSql.LowercaseRepository(repository) },
            transaction: null,
            ct);
    }

    public async Task<IReadOnlyList<JudgedFinding>> TriagedSinceAsync(
        RepositoryId repository, DateTimeOffset since, int take, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<FindingRow>(
            """
            select id, source, text, path, evidence, category, created_at, verdict, verdict_reason
            from findings
            where repo = @repo and triaged_at >= @since
            order by triaged_at desc, id desc
            limit @take
            """,
            new { repo = TaskSql.LowercaseRepository(repository), since = since.ToUniversalTime(), take },
            transaction: null,
            ct);
        return [.. rows.Select(row => new JudgedFinding(
            Finding: ToSummary(row),
            Verdict: FindingVerdictNames.TryParse(row.Verdict, out var verdict)
                ? verdict
                : throw Unknown(row, column: "verdict", value: row.Verdict),
            Reason: row.VerdictReason))];
    }

    private static FindingSummary ToSummary(FindingRow row) => new(
        Key: new FindingKey(row.Id),
        Source: FindingSourceNames.TryParse(row.Source, out var source)
            ? source
            : throw Unknown(row, column: "source", value: row.Source),
        Text: row.Text,
        Path: row.Path,
        Evidence: row.Evidence,
        Category: row.Category,
        CreatedAt: TaskSql.ToUtc(row.CreatedAt));

    private static StoredDataException Unknown(FindingRow row, string column, string value) =>
        TaskSql.Unknown(table: FindingsTable, key: new FindingKey(row.Id).ToString(), column: column, value: value);

    private static (FindingSource Source, long? Task, long? Job) SourceAndOwnerOf(NewFinding finding) => finding switch
    {
        NewFinding.FromReviewer reviewed => (FindingSource.Reviewer, reviewed.Task.Value, null),
        NewFinding.FromSweep swept => (FindingSource.Sweep, null, swept.Job.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(finding), finding, "Unknown new finding."),
    };

    private sealed class FindingRow
    {
        public long Id { get; set; }

        public string Source { get; set; } = "";

        public string Text { get; set; } = "";

        public string? Path { get; set; }

        public string? Evidence { get; set; }

        public string? Category { get; set; }

        public DateTime CreatedAt { get; set; }

        public string Verdict { get; set; } = "";

        public string VerdictReason { get; set; } = "";
    }
}
