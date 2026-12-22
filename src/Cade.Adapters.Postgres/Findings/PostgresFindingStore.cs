using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Ports;
using Cade.Domain.Findings;
using Npgsql;

namespace Cade.Adapters.Postgres.Findings;

internal sealed class PostgresFindingStore(NpgsqlDataSource db) : IFindingStore
{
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

    private static (FindingSource Source, long? Task, long? Job) SourceAndOwnerOf(NewFinding finding) => finding switch
    {
        NewFinding.FromReviewer reviewed => (FindingSource.Reviewer, reviewed.Task.Value, null),
        NewFinding.FromSweep swept => (FindingSource.Sweep, null, swept.Job.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(finding), finding, "Unknown new finding."),
    };
}
