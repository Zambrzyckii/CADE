using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Intake;
using Cade.Application.Ports;
using Cade.Application.Verification;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Runs;

internal sealed class PostgresRunEvidenceStore(NpgsqlDataSource db) : IRunEvidenceStore
{
    private const string SplitKey = "split";
    private const string SplitProblemsKey = "splitProblems";
    private const string TriageKey = "triage";
    private const string TriageProblemsKey = "triageProblems";

    public async Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update runs
            set result = coalesce(result, '{}'::jsonb) ||
            jsonb_build_object('verification', @document::jsonb, 'verifiedAt', now())
            where id = @run
            """,
            new { run = run.Value, document = RunEvidenceCodec.Serialize(report) },
            transaction: null,
            ct);
        RequireRow(updated, run);
    }

    public async Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update runs
            set result = coalesce(result, '{}'::jsonb)
                || jsonb_build_object('verdict', @document::jsonb, 'commit', @commit, 'recordedAt', now())
            where id = @run
            """,
            new { run = run.Value, commit = commit.Value, document = RunEvidenceCodec.Serialize(verdict) },
            transaction: null,
            ct);
        RequireRow(updated, run);
    }

    public async Task SaveQuestionAsync(RunId run, string question, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update runs
            set result = coalesce(result, '{}'::jsonb) || jsonb_build_object('question', @question, 'askedAt', now())
            where id = @run
            """,
            new { run = run.Value, question = RunEvidenceCodec.Clean(question) },
            transaction: null,
            ct);
        RequireRow(updated, run);
    }

    public async Task SaveSplitAsync(RunId run, SplitAnswer answer, CancellationToken ct)
    {
        var (key, document) = answer switch
        {
            SplitAnswer.Accepted accepted => (SplitKey, RunEvidenceCodec.Serialize(accepted.Proposal)),
            SplitAnswer.Refused refused => (SplitProblemsKey, RunEvidenceCodec.Serialize(refused.Problems)),
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Unknown split answer."),
        };
        await SaveAnswerAsync(run, key: key, document: document, ct);
    }

    public async Task SaveTriageAsync(RunId run, TriageAnswer answer, CancellationToken ct)
    {
        var (key, document) = answer switch
        {
            TriageAnswer.Accepted accepted => (TriageKey, RunEvidenceCodec.Serialize(accepted.Items)),
            TriageAnswer.Refused refused => (TriageProblemsKey, RunEvidenceCodec.Serialize(refused.Problems)),
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Unknown triage answer."),
        };
        await SaveAnswerAsync(run, key: key, document: document, ct);
    }

    public async Task<AttemptEvidence> ReadAttemptAsync(TaskKey task, int attempt, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = (await connection.QueryAsync<AttemptRow>(
            """
            select id, (result->'verification')::text as verification, (result->'verdict')::text as verdict,
                   result->>'question' as question, (result->'split')::text as split,
                   (result->'splitProblems')::text as split_problems
            from runs
            where task_id = @taskId and attempt = @attempt
            order by started_at, id
            """,
            new { taskId = task, attempt },
            transaction: null,
            ct)).ToList();

        var verified = rows.LastOrDefault(row => row.Verification is not null);
        var reviewed = rows.LastOrDefault(row => row.Verdict is not null);
        var planned = rows.LastOrDefault(row => row.Split is not null);
        var refused = rows.LastOrDefault(row => row.SplitProblems is not null);
        return new AttemptEvidence(
            RunIds: [.. rows.Select(row => RunEvidenceCodec.ReadRunId(row.Id))],
            Verification: verified is { Verification: { } report }
                ? RunEvidenceCodec.ReadVerification(run: verified.Id, json: report)
                : null,
            Verdict: reviewed is { Verdict: { } verdict } ? RunEvidenceCodec.ReadVerdict(run: reviewed.Id, json: verdict) : null,
            Question: rows.LastOrDefault(row => row.Question is not null)?.Question,
            Split: planned is { Split: { } split } ? RunEvidenceCodec.ReadSplit(run: planned.Id, json: split) : null,
            SplitProblems: refused is { SplitProblems: { } problems }
                ? RunEvidenceCodec.ReadSplitProblems(run: refused.Id, json: problems)
                : null);
    }

    private async Task SaveAnswerAsync(RunId run, string key, string document, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update runs
            set result = coalesce(result, '{}'::jsonb)
                || jsonb_build_object(@key::text, @document::jsonb, 'recordedAt', now())
            where id = @run
            """,
            new { run = run.Value, key, document },
            transaction: null,
            ct);
        RequireRow(updated, run);
    }

    private sealed class AttemptRow
    {
        public string Id { get; set; } = "";

        public string? Verification { get; set; }

        public string? Verdict { get; set; }

        public string? Question { get; set; }

        public string? Split { get; set; }

        public string? SplitProblems { get; set; }
    }

    private static void RequireRow(int updated, RunId run)
    {
        if (updated == 0)
        {
            throw new InvalidOperationException($"No run {run.Value} exists.");
        }
    }
}
