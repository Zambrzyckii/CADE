using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Night;
using Cade.Application.Ports;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Npgsql;

namespace Cade.Adapters.Postgres.Night;

internal sealed class PostgresJobLedger(NpgsqlDataSource db) : IJobLedger
{
    public async Task<IReadOnlyList<InterruptedJob>> EndInterruptedAsync(string reason, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<InterruptedRow>(
            """
            update jobs set outcome = @outcome, reason = @reason, finished_at = now()
            where outcome is null
            returning repo, night
            """,
            new { outcome = JobOutcomeNames.Name(JobOutcome.Failed), reason },
            transaction: null,
            ct);
        return [.. rows.Select(row => new InterruptedJob(RepositoryId.Parse(row.Repo), row.Night))];
    }

    public async Task<JobKey?> OpenAsync(RepositoryId repository, NightWindow window, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var created = await connection.QuerySingleOrDefaultAsync<long?>(
            """
            insert into jobs (kind, repo, night, window_start, window_end)
            values (@kind, @repo, @night, @windowStart, @windowEnd)
            on conflict (repo, night) do nothing
            returning id
            """,
            new
            {
                kind = JobKindNames.Night,
                repo = TaskSql.LowercaseRepository(repository),
                night = window.Night,
                windowStart = window.Start.ToUniversalTime(),
                windowEnd = window.End.ToUniversalTime(),
            },
            transaction: null,
            ct);
        return created is { } id ? new JobKey(id) : null;
    }

    public async Task RecordGateAsync(JobKey job, SelfStartResult gate, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """update jobs set gate = @gate::jsonb where id = @job and outcome is null""",
            new { job = job.Value, gate = JobCodec.Serialize(gate) },
            transaction: null,
            ct);
        RequireRow(updated, job);
    }

    public async Task RecordProgressAsync(JobKey job, JobProgress progress, int? findingsWaiting, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update jobs set progress = @progress, findings_waiting = coalesce(@findingsWaiting, findings_waiting)
            where id = @job and outcome is null
            """,
            new { job = job.Value, progress = JobProgressNames.Name(progress), findingsWaiting },
            transaction: null,
            ct);
        RequireRow(updated, job);
    }

    public async Task RecordRunStartAsync(JobKey job, decimal budgetUsd, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update jobs set runs_started = runs_started + 1, cost_usd = cost_usd + @budgetUsd
            where id = @job and outcome is null
            """,
            new { job = job.Value, budgetUsd },
            transaction: null,
            ct);
        RequireRow(updated, job);
    }

    public async Task RecordRunCostAsync(JobKey job, decimal budgetUsd, decimal costUsd, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """update jobs set cost_usd = cost_usd - @budgetUsd + @costUsd where id = @job and outcome is null""",
            new { job = job.Value, budgetUsd, costUsd },
            transaction: null,
            ct);
        RequireRow(updated, job);
    }

    public async Task<NightTotals> NightTotalsAsync(DateOnly night, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await connection.QuerySingleAsync<TotalsRow>(
            """
            select coalesce(sum(runs_started), 0)::int as runs, coalesce(sum(cost_usd), 0) as cost_usd
            from jobs where night = @night
            """,
            new { night },
            transaction: null,
            ct);
        return new NightTotals(Runs: row.Runs, CostUsd: row.CostUsd);
    }

    public async Task FinishAsync(JobKey job, JobOutcome outcome, string? reason, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update jobs set outcome = @outcome, reason = @reason, finished_at = now()
            where id = @job and outcome is null
            """,
            new { job = job.Value, outcome = JobOutcomeNames.Name(outcome), reason = RunEvidenceCodec.Clean(reason) },
            transaction: null,
            ct);
        RequireRow(updated, job);
    }

    private static void RequireRow(int updated, JobKey job)
    {
        if (updated == 0)
        {
            throw new InvalidOperationException($"Job {job} does not exist or already has an outcome.");
        }
    }

    private sealed class InterruptedRow
    {
        public string Repo { get; set; } = "";

        public DateOnly Night { get; set; }
    }

    private sealed class TotalsRow
    {
        public int Runs { get; set; }

        public decimal CostUsd { get; set; }
    }
}
