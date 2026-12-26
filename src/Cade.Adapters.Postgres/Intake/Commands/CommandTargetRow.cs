namespace Cade.Adapters.Postgres.Intake.Commands;

internal sealed class CommandTargetRow
{
    public string Status { get; set; } = "";

    public int Attempt { get; set; }

    public string? MergeState { get; set; }

    public bool OpenSplit { get; set; }
}
