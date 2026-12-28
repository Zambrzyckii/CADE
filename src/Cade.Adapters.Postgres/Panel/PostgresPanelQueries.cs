using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Panel.Nights;
using Cade.Adapters.Postgres.Panel.Runs;
using Cade.Adapters.Postgres.Panel.Tasks;
using Cade.Adapters.Postgres.Panel.Waiting;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Panel;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Panel;

internal sealed class PostgresPanelQueries(NpgsqlDataSource db, IRunEvidenceStore evidence) : IPanelQueries
{
    public async Task<IReadOnlyList<ActiveTaskRow>> ListActiveAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await ActiveTaskRowSql.ListAsync(connection, ct);
        return [.. rows.Select(ActiveTaskRowSql.ToActiveTask)];
    }

    public async Task<IReadOnlyList<WaitingItem>> ListWaitingAsync(CancellationToken ct)
    {
        var read = await ReadWaitingAsync(ct);
        return await WaitingItems.ToItemsAsync(read, evidence, ct);
    }

    public async Task<IReadOnlyList<RunRow>> ListRunsAsync(DateTimeOffset since, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await RunRowSql.SinceAsync(connection, since, ct);
        return [.. rows.Select(RunRowSql.ToRun)];
    }

    public async Task<IReadOnlyList<NightRow>> ListNightsAsync(int nights, TimeSpan runLimit, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var snapshot = await connection.BeginSnapshotAsync(ct);
        return await NightRowSql.ListAsync(connection, snapshot, nights, runLimit, ct);
    }

    public async Task<IReadOnlyList<TaskRow>> ListTasksAsync(int take, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await TaskRowSql.ListAsync(connection, take, ct);
        return [.. rows.Select(TaskRowSql.ToTask)];
    }

    public async Task<IReadOnlyList<TaskRow>> ListTasksAmongAsync(IReadOnlyCollection<TaskKey> tasks, CancellationToken ct)
    {
        if (tasks.Count == 0)
        {
            return [];
        }

        var ids = tasks.Select(task => task.Value).ToArray();
        await using var connection = await db.OpenAsync(ct);
        var rows = await TaskRowSql.AmongAsync(connection, ids, ct);
        return [.. rows.Select(TaskRowSql.ToTask)];
    }

    public async Task<TaskDetail?> FindTaskAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var snapshot = await connection.BeginSnapshotAsync(ct);
        var row = await TaskRowSql.FindAsync(connection, snapshot, task, ct);
        if (row is null)
        {
            return null;
        }

        var spec = await TaskRowSql.SpecAsync(connection, snapshot, task, ct);
        var runs = await RunRowSql.OfTaskAsync(connection, snapshot, task, ct);
        var pullRequestText = await TaskRowSql.PullRequestTextAsync(connection, snapshot, task, ct);
        return new TaskDetail(TaskRowSql.ToTask(row), spec, [.. runs.Select(RunRowSql.ToRun)], pullRequestText);
    }

    public async Task<OpenMergeDecision?> FindOpenMergeDecisionAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await WaitingSql.MergesAsync(connection, transaction: null, [task.Value], ct);
        return rows.Select(WaitingItems.ToMergeDecision).SingleOrDefault();
    }

    public async Task<RunRow?> FindRunAsync(RunId run, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await RunRowSql.FindAsync(connection, run, ct);
        return row is null ? null : RunRowSql.ToRun(row);
    }

    public async Task<IReadOnlySet<RunId>> EndedAmongAsync(IReadOnlyCollection<RunId> runs, CancellationToken ct)
    {
        if (runs.Count == 0)
        {
            return new HashSet<RunId>();
        }

        await using var connection = await db.OpenAsync(ct);
        var ended = await RunRowSql.EndedAmongAsync(connection, runs, ct);
        return ended.Select(RunEvidenceCodec.ReadRunId).ToHashSet();
    }

    private async Task<WaitingRead> ReadWaitingAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var snapshot = await connection.BeginSnapshotAsync(ct);
        return await WaitingSql.ReadAsync(connection, snapshot, ct);
    }
}
