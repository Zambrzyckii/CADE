namespace Apss.Worker.Runs;

public sealed record RunRecord(
    string RunId, string TaskId, string Repo, string BaseBranch, string BaseCommit,
    string RepoCommit, bool RepoDirty, string HarnessTree, bool HarnessDirty,
    string ClaudeVersion, string Model, string ImageId, string Runtime,
    string? SessionId, string? Subtype, bool? IsError, int? NumTurns, decimal? TotalCostUsd, int ToolCalls,
    long? ExitCode, DateTimeOffset StartedAt, TimeSpan Duration,
    RunOutcome Outcome, Uri? PullRequest, string? Error);
