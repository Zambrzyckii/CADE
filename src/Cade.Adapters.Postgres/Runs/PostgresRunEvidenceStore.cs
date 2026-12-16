using Cade.Application.Intake;
using Cade.Application.Ports;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres.Runs;

internal sealed class PostgresRunEvidenceStore(NpgsqlDataSource db) : IRunEvidenceStore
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
            new { run = run.Value, document = RunEvidenceCodec.Serialize(report) },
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
            new { run = run.Value, commit = commit.Value, document = RunEvidenceCodec.Serialize(verdict) },
            cancellationToken: ct));
        RequireRow(updated, run);
    }

    public async Task SaveQuestionAsync(RunId run, string question, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        var updated = await connection.ExecuteAsync(new CommandDefinition(
            """
            update runs
            set result = coalesce(result, '{}'::jsonb) || jsonb_build_object('question', @question, 'askedAt', now())
            where id = @run
            """,
            new { run = run.Value, question = RunEvidenceCodec.Clean(question) },
            cancellationToken: ct));
        RequireRow(updated, run);
    }

    public async Task<AttemptEvidence> ReadAttemptAsync(long taskId, int attempt, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        var rows = (await connection.QueryAsync<AttemptRow>(new CommandDefinition(
            """
            select id, (result->'verification')::text as verification, (result->'verdict')::text as verdict,
                   result->>'question' as question
            from runs
            where task_id = @taskId and attempt = @attempt
            order by started_at, id
            """,
            new { taskId, attempt },
            cancellationToken: ct))).ToList();

        var verification = rows.LastOrDefault(row => row.Verification is not null)?.Verification;
        var verdict = rows.LastOrDefault(row => row.Verdict is not null)?.Verdict;
        return new AttemptEvidence(
            [.. rows.Select(row => RunId.Parse(row.Id))],
            verification is null ? null : RunEvidenceCodec.ReadVerification(verification),
            verdict is null ? null : RunEvidenceCodec.ReadVerdict(verdict),
            rows.LastOrDefault(row => row.Question is not null)?.Question);
    }

    private sealed class AttemptRow
    {
        public string Id { get; set; } = "";

        public string? Verification { get; set; }

        public string? Verdict { get; set; }

        public string? Question { get; set; }
    }

    private static void RequireRow(int updated, RunId run)
    {
        if (updated == 0)
        {
            throw new InvalidOperationException($"No run {run.Value} exists.");
        }
    }
}
