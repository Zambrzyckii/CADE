using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Domain.Harness;
using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Runs;

internal sealed record RunRecordDocument(
    string RunId, RunKind Kind, string TaskId, string Repo, string BaseBranch, string BaseCommit,
    string RepoCommit, bool RepoDirty, string HarnessTree, bool HarnessDirty,
    string ClaudeVersion, string Model, string ImageId, string Runtime,
    string? SessionId, string? Subtype, bool? IsError, int? NumTurns, decimal? TotalCostUsd, int ToolCalls,
    long? ExitCode, DateTimeOffset StartedAt, TimeSpan Duration,
    RunOutcome Outcome, string? Error)
{
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static RunRecordDocument From(RunRecord record)
    {
        var (identity, provenance, agent, result) = (record.Identity, record.Provenance, record.Telemetry, record.Result);
        return new RunRecordDocument(
            identity.Run.Value, identity.Kind, identity.Task.Value, identity.Repository.ToString(), identity.BaseBranch.Value,
            identity.BaseCommit?.Value ?? "",
            provenance.HarnessVersion.RepositoryTree.Sha, provenance.HarnessVersion.RepositoryTree.State == WorkingTreeState.Dirty,
            provenance.HarnessVersion.HarnessTree.Sha, provenance.HarnessVersion.HarnessTree.State == WorkingTreeState.Dirty,
            provenance.AgentVersion.Version, provenance.Model, provenance.ImageId, provenance.Runtime,
            agent?.Session?.SessionId, agent?.Finished?.Subtype, agent?.Finished?.IsError,
            agent?.Finished?.NumTurns, agent?.Finished?.TotalCostUsd, agent?.ToolCalls ?? 0,
            agent?.ExitCode, result.StartedAt, result.Duration,
            result.Outcome, result.Error);
    }
}
