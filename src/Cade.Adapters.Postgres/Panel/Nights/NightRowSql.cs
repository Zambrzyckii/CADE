using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Panel.Runs;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Panel;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Npgsql;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Nights;

internal static class NightRowSql
{
    internal static async Task<IReadOnlyList<NightRow>> ListAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, int nights, TimeSpan runLimit, CancellationToken ct)
    {
        var jobs = (await connection.QueryAsync<JobSelectRow>(
            """
            select id, repo, night, window_start, window_end, outcome, progress, reason, runs_started, finished_at,
                window_end + @runLimit < now() as is_window_over
            from jobs
            where night in (select distinct night from jobs order by night desc limit @nights)
            order by night desc, repo
            """,
            new { nights, runLimit },
            snapshot,
            ct)).ToList();
        var ids = jobs.Select(job => job.Id).ToArray();
        var runs = (await RunRowSql.OfJobsAsync(connection, snapshot, ids, ct)).ToLookup(run => run.JobId);
        var findings = (await connection.QueryAsync<NightFindingSelectRow>(
            """
            select f.id, f.job_id, f.text, f.path, f.category, f.verdict, f.verdict_reason, i.number as issue,
                coalesce(f.duplicate_of_issue, original_issue.number, original.duplicate_of_issue) as duplicate_of_issue
            from findings f
            left join issues i on i.id = f.issue_id
            left join findings original on original.id = f.duplicate_of_finding_id
            left join issues original_issue on original_issue.id = original.issue_id
            where f.job_id = any(@ids)
            order by f.created_at, f.id
            """,
            new { ids },
            snapshot,
            ct)).ToLookup(finding => finding.JobId);

        return [.. jobs.Select(job => ToNight(job, runs[job.Id], findings[job.Id]))];
    }

    private static NightRow ToNight(
        JobSelectRow row, IEnumerable<RunSelectRow> runs, IEnumerable<NightFindingSelectRow> findings)
    {
        var job = new JobKey(row.Id);
        RunRow[] rows = [.. runs.Select(RunRowSql.ToRun)];
        return new NightRow(
            Job: job,
            Repository: RunRowSql.JobRepository(job, row.Repo),
            Night: row.Night,
            WindowStart: TaskSql.ToUtc(row.WindowStart),
            WindowEnd: TaskSql.ToUtc(row.WindowEnd),
            Outcome: row.Outcome is { } outcome
                ? Word<JobOutcome>(
                    JobOutcomeNames.TryParse, table: JobsTable, key: job.ToString(), column: "outcome", value: outcome)
                : null,
            Progress: Word<JobProgress>(
                JobProgressNames.TryParse, table: JobsTable, key: job.ToString(), column: "progress", value: row.Progress),
            Reason: row.Reason,
            RunsStarted: row.RunsStarted,
            CostUsd: rows.Sum(run => run.CostUsd ?? 0),
            FinishedAt: row.FinishedAt is { } finished ? TaskSql.ToUtc(finished) : null,
            IsWindowOver: row.IsWindowOver,
            Runs: rows,
            Findings: [.. findings.Select(ToNightFinding)]);
    }

    private static NightFinding ToNightFinding(NightFindingSelectRow row)
    {
        var key = new FindingKey(row.Id);
        return new NightFinding(
            Key: key,
            Text: row.Text,
            Path: row.Path,
            Category: row.Category,
            Verdict: row.Verdict is { } verdict
                ? Word<FindingVerdict>(
                    FindingVerdictNames.TryParse, table: FindingsTable, key: key.ToString(), column: "verdict", value: verdict)
                : null,
            VerdictReason: row.VerdictReason,
            Issue: row.Issue is { } issue ? new IssueNumber(issue) : null,
            DuplicateOfIssue: row.DuplicateOfIssue is { } original ? new IssueNumber(original) : null);
    }
}
