using Cade.Application.Ports;
using Cade.Domain.Harness;
using Cade.Domain.Runs;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres.Runs;

internal sealed class PostgresRunRecordStore(IRunRecordStore inner, NpgsqlDataSource db) : IRunRecordStore
{
    public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
    {
        var location = await inner.SaveAsync(record, ct);
        var (identity, provenance, agent, result) = (record.Identity, record.Provenance, record.Telemetry, record.Result);

        await using var connection = await db.OpenAsync(ct);
        var inserted = await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into runs (
                id, task_id, attempt, kind, base_branch, base_commit, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, session_id, subtype, is_error, num_turns, total_cost_usd,
                tool_calls, exit_code, started_at, duration_ms, outcome, error, record_path)
            select @id, t.id, t.attempt, @kind, @baseBranch, @baseCommit, @repoCommit, @repoDirty, @harnessTree, @harnessDirty,
                @agentCli, @agentVersion, @model, @imageId, @runtime, @sessionId, @subtype, @isError, @numTurns, @totalCostUsd,
                @toolCalls, @exitCode, @startedAt, @durationMs, @outcome, @error, @recordPath
            from tasks t
            where t.slug = @slug
            """,
            new
            {
                id = identity.Run.Value,
                slug = identity.Task.Value,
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
            },
            cancellationToken: ct));

        if (inserted == 0)
        {
            throw new InvalidOperationException($"No task {identity.Task.Value} exists for run {identity.Run.Value}.");
        }

        return location;
    }
}
