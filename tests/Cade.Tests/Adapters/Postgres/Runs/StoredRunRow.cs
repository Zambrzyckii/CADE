namespace Cade.Tests.Adapters.Postgres.Runs;

internal sealed class StoredRunRow
{
    public string Id { get; set; } = "";

    public long TaskId { get; set; }

    public long ExpectedTaskId { get; set; }

    public int Attempt { get; set; }

    public string Kind { get; set; } = "";

    public string BaseBranch { get; set; } = "";

    public string? BaseCommit { get; set; }

    public string RepoCommit { get; set; } = "";

    public bool RepoDirty { get; set; }

    public string HarnessTree { get; set; } = "";

    public bool HarnessDirty { get; set; }

    public string AgentVersion { get; set; } = "";

    public string Model { get; set; } = "";

    public string ImageId { get; set; } = "";

    public string Runtime { get; set; } = "";

    public string? SessionId { get; set; }

    public string? Subtype { get; set; }

    public bool? IsError { get; set; }

    public int? NumTurns { get; set; }

    public decimal? TotalCostUsd { get; set; }

    public int ToolCalls { get; set; }

    public long? ExitCode { get; set; }

    public DateTime StartedAt { get; set; }

    public long DurationMs { get; set; }

    public string Outcome { get; set; } = "";

    public string? Error { get; set; }

    public string RecordPath { get; set; } = "";
}
