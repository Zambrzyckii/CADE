using Cade.Application.Ports;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres;

internal sealed class PostgresRunResultStore(NpgsqlDataSource db) : IRunResultStore
{
    public async Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        var updated = await connection.ExecuteAsync(new CommandDefinition(
            """
            update runs
            set result = coalesce(result, '{}'::jsonb) || jsonb_build_object('verification', @document::jsonb, 'verifiedAt', now())
            where id = @run
            """,
            new { run = run.Value, document = RunResultCodec.Serialize(report) },
            cancellationToken: ct));
        RequireRow(updated, run);
    }

    public async Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        var updated = await connection.ExecuteAsync(new CommandDefinition(
            """
            update runs
            set result = coalesce(result, '{}'::jsonb)
                || jsonb_build_object('verdict', @document::jsonb, 'commit', @commit, 'recordedAt', now())
            where id = @run
            """,
            new { run = run.Value, commit = commit.Value, document = RunResultCodec.Serialize(verdict) },
            cancellationToken: ct));
        RequireRow(updated, run);
    }

    private static void RequireRow(int updated, RunId run)
    {
        if (updated == 0)
        {
            throw new InvalidOperationException($"No run {run.Value} exists.");
        }
    }
}
