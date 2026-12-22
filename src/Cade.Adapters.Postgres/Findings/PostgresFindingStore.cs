using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Night;
using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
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

    public async Task<int> ApplyTriageAsync(
        JobKey job, RunId triageRun, IReadOnlyList<TriagedFinding> findings, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await EnsureTriageRecordedAsync(connection, transaction, job, triageRun, ct);

        // Two triages at the same time lock the findings in one order, so the second one waits and finds the verdicts of the
        // first instead of a deadlock.
        var filed = 0;
        foreach (var finding in findings.OrderBy(finding => finding.Item.Finding.Value))
        {
            await JudgeAsync(connection, transaction, triageRun, finding.Item, ct);
            if (finding is TriagedFinding.Filed toFile)
            {
                await InsertDecisionAsync(connection, transaction, triageRun, toFile.File, ct);
                await TaskSql.InsertFindingActionAsync(connection, transaction, toFile.File.Finding, toFile.Action, ct);
                filed++;
            }
        }

        await transaction.CommitAsync(ct);
        return filed;
    }

    private static async Task EnsureTriageRecordedAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, JobKey job, RunId triageRun, CancellationToken ct)
    {
        var recorded = await connection.QuerySingleAsync<bool>(
            """
            select exists (select 1 from runs
                           where id = @run and job_id = @job
                             and result->'triage' is not null and result->>'recordedAt' is not null)
            """,
            new { run = triageRun.Value, job = job.Value },
            transaction,
            ct);
        if (!recorded)
        {
            throw new InvalidOperationException($"Triage run {triageRun.Value} of job {job} has no recorded verdicts.");
        }
    }

    private static async Task JudgeAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RunId triageRun, FindingVerdictItem item,
        CancellationToken ct)
    {
        var (verdict, originalFinding, originalIssue) = VerdictOf(item);
        var judged = await connection.ExecuteAsync(
            """
            update findings
            set verdict = @verdict, verdict_reason = @reason, verdict_run_id = @run,
                duplicate_of_finding_id = @originalFinding, duplicate_of_issue = @originalIssue, triaged_at = now()
            where id = @finding and verdict is null
            """,
            new
            {
                verdict = FindingVerdictNames.Name(verdict),
                reason = RunEvidenceCodec.Clean(item.Reason),
                run = triageRun.Value,
                originalFinding,
                originalIssue,
                finding = item.Finding.Value,
            },
            transaction,
            ct);
        if (judged == 0)
        {
            throw new InvalidOperationException($"Finding {item.Finding} does not exist or already has a verdict.");
        }
    }

    // The proposal time is the time the triage run recorded its verdicts, as for the proposal of a merge and of a split.
    private static async Task InsertDecisionAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RunId triageRun, FindingVerdictItem.File file,
        CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            insert into decisions (finding_id, action, category, proposal, proposal_run_id, proposed_at, payload)
            select @finding, @fileFinding, @category, @proposal, id, (result->>'recordedAt')::timestamptz, @payload::jsonb
            from runs where id = @run
            """,
            new
            {
                finding = file.Finding.Value,
                fileFinding = DecisionNames.FileFindingAction,
                category = TriagedFinding.Filed.Category,
                proposal = DecisionNames.FileProposal,
                run = triageRun.Value,
                payload = RunEvidenceCodec.Serialize(file.Issue),
            },
            transaction,
            ct);
    }

    private static (FindingVerdict Verdict, long? OriginalFinding, int? OriginalIssue) VerdictOf(FindingVerdictItem item) =>
        item switch
        {
            FindingVerdictItem.File => (FindingVerdict.File, null, null),
            FindingVerdictItem.Reject => (FindingVerdict.Reject, null, null),
            FindingVerdictItem.DuplicateOfFinding duplicate => (FindingVerdict.Duplicate, duplicate.Original.Value, null),
            FindingVerdictItem.DuplicateOfIssue duplicate => (FindingVerdict.Duplicate, null, duplicate.Original.Value),
            _ => throw new ArgumentOutOfRangeException(nameof(item), item, "Unknown finding verdict item."),
        };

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
