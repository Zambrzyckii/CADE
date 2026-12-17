using Cade.Application.Intake;
using Cade.Application.Ports;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres.Runs;

internal sealed class PostgresRunEvidenceStore(NpgsqlDataSource db) : IRunEvidenceStore
{
    public async Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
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
        await using var connection = await db.OpenAsync(ct);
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
        await using var connection = await db.OpenAsync(ct);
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

    public async Task<AttemptEvidence> ReadAttemptAsync(TaskKey task, int attempt, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = (await connection.QueryAsync<AttemptRow>(new CommandDefinition(
            """
            select id, (result->'verification')::text as verification, (result->'verdict')::text as verdict,
                   result->>'question' as question
            from runs
            where task_id = @taskId and attempt = @attempt
            order by started_at, id
            """,
            new { taskId = task, attempt },
            cancellationToken: ct))).ToList();

        var verified = rows.LastOrDefault(row => row.Verification is not null);
        var reviewed = rows.LastOrDefault(row => row.Verdict is not null);
        return new AttemptEvidence(
            [.. rows.Select(row => RunEvidenceCodec.ReadRunId(row.Id))],
            verified is { Verification: { } report } ? RunEvidenceCodec.ReadVerification(run: verified.Id, json: report) : null,
            reviewed is { Verdict: { } verdict } ? RunEvidenceCodec.ReadVerdict(run: reviewed.Id, json: verdict) : null,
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
