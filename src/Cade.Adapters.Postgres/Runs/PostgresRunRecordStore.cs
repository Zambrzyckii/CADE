using Cade.Adapters.Postgres.Connection;
using Cade.Application.Ports.Runs;
using Cade.Domain.Harness;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Runs.Record;
using Npgsql;

namespace Cade.Adapters.Postgres.Runs;

internal sealed class PostgresRunRecordStore(IRunRecordStore inner, NpgsqlDataSource db) : IRunRecordStore
{
    public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
    {
        var location = await inner.SaveAsync(record, ct);
        var (identity, provenance, agent, result) = (record.Identity, record.Provenance, record.Telemetry, record.Result);

        await using var connection = await db.OpenAsync(ct);
        var inserted = await connection.ExecuteAsync(
            """
            insert into runs (
                id, task_id, attempt, job_id, kind, base_branch, base_commit, repo_commit, repo_dirty, harness_tree,
                harness_dirty, agent_cli, agent_version, model, image_id, runtime, session_id, subtype, is_error, num_turns,
                total_cost_usd, tool_calls, exit_code, started_at, duration_ms, outcome, error, record_path, document)
            select @id, owner.task_id, coalesce(@attempt, owner.attempt), owner.job_id, @kind, @baseBranch, @baseCommit,
                @repoCommit, @repoDirty, @harnessTree, @harnessDirty, @agentCli, @agentVersion, @model, @imageId, @runtime,
                @sessionId, @subtype, @isError, @numTurns, @totalCostUsd, @toolCalls, @exitCode, @startedAt, @durationMs,
                @outcome, @error, @recordPath, @document
            from (
                select t.id as task_id, t.attempt, null::bigint as job_id
                from tasks t
                where @job is null and t.slug = @slug
                union all
                select null, null, j.id
                from jobs j
                where j.id = @job
            ) as owner
            """,
            new
            {
                id = identity.Run.Value,
                slug = identity.Task.Value,
                job = identity.Job?.Value,
                attempt = identity.Attempt,
                kind = RunKindNames.Name(identity.Kind),
                baseBranch = identity.BaseBranch.Value,
                baseCommit = identity.BaseCommit?.Value,
                repoCommit = provenance.HarnessVersion.RepositoryTree.Sha.Value,
                repoDirty = provenance.HarnessVersion.RepositoryTree.State == WorkingTreeState.Dirty,
                harnessTree = provenance.HarnessVersion.HarnessTree.Sha.Value,
                harnessDirty = provenance.HarnessVersion.HarnessTree.State == WorkingTreeState.Dirty,
                agentCli = provenance.AgentVersion.CliName,
                agentVersion = provenance.AgentVersion.Version,
                model = provenance.Model,
                imageId = provenance.ImageId,
                runtime = provenance.Runtime,
                sessionId = agent?.Session?.SessionId,
                subtype = agent?.Finished?.Subtype,
                isError = agent?.Finished?.IsError,
                numTurns = agent?.Finished?.NumTurns,
                totalCostUsd = agent?.Finished?.TotalCostUsd,
                toolCalls = agent?.ToolCalls ?? 0,
                exitCode = agent?.ExitCode,
                startedAt = result.StartedAt.ToUniversalTime(),
                durationMs = (long)result.Duration.TotalMilliseconds,
                outcome = RunOutcomeNames.Name(result.Outcome),
                error = result.Error,
                recordPath = location,
                document = result.Document is { } ended ? AgentDocumentOutcomeNames.Name(ended) : null,
            },
            transaction: null,
            ct);

        if (inserted == 0)
        {
            var owner = identity.Job is { } job ? $"job {job}" : $"task {identity.Task.Value}";
            throw new InvalidOperationException($"No {owner} exists for run {identity.Run.Value}.");
        }

        return location;
    }
}
