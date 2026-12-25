using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cade.Domain.Harness;
using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Runs;

internal sealed record RunRecordDocument(
    string RunId, RunKind Kind, string TaskId, string Repo, string BaseBranch, string BaseCommit,
    string RepoCommit, bool RepoDirty, string HarnessTree, bool HarnessDirty,
    string AgentCli, string AgentVersion, string Model, string ImageId, string Runtime,
    string? SessionId, string? Subtype, bool? IsError, int? NumTurns, decimal? TotalCostUsd, int ToolCalls,
    long? ExitCode, DateTimeOffset StartedAt, TimeSpan Duration,
    RunOutcome Outcome, string? Error, long? JobId = null)
{
    private const string LegacyAgentCli = "Claude Code";

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// A file written before agentCli and agentVersion existed holds claudeVersion instead.
    /// That was the version of the only CLI then.
    /// </summary>
    public static RunRecordDocument Parse(string json)
    {
        var document = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("A run record must be a JSON object.");
        if (!document.ContainsKey("agentVersion") && document.TryGetPropertyValue("claudeVersion", out var version))
        {
            document.Remove("claudeVersion");
            document["agentCli"] = LegacyAgentCli;
            document["agentVersion"] = version;
        }

        return document.Deserialize<RunRecordDocument>(JsonOptions)
            ?? throw new JsonException("A run record must be a JSON object.");
    }

    public static RunRecordDocument From(RunRecord record)
    {
        var (identity, provenance, agent, result) = (record.Identity, record.Provenance, record.Telemetry, record.Result);
        return new RunRecordDocument(
            RunId: identity.Run.Value,
            Kind: identity.Kind,
            TaskId: identity.Task.Value,
            Repo: identity.Repository.ToString(),
            BaseBranch: identity.BaseBranch.Value,
            BaseCommit: identity.BaseCommit?.Value ?? "",
            RepoCommit: provenance.HarnessVersion.RepositoryTree.Sha.Value,
            RepoDirty: provenance.HarnessVersion.RepositoryTree.State == WorkingTreeState.Dirty,
            HarnessTree: provenance.HarnessVersion.HarnessTree.Sha.Value,
            HarnessDirty: provenance.HarnessVersion.HarnessTree.State == WorkingTreeState.Dirty,
            AgentCli: provenance.AgentVersion.CliName,
            AgentVersion: provenance.AgentVersion.Version,
            Model: provenance.Model,
            ImageId: provenance.ImageId,
            Runtime: provenance.Runtime,
            SessionId: agent?.Session?.SessionId,
            Subtype: agent?.Finished?.Subtype,
            IsError: agent?.Finished?.IsError,
            NumTurns: agent?.Finished?.NumTurns,
            TotalCostUsd: agent?.Finished?.TotalCostUsd,
            ToolCalls: agent?.ToolCalls ?? 0,
            ExitCode: agent?.ExitCode,
            StartedAt: result.StartedAt,
            Duration: result.Duration,
            Outcome: result.Outcome,
            Error: result.Error,
            JobId: identity.Job?.Value);
    }
}
