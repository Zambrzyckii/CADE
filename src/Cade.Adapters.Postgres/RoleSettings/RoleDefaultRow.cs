namespace Cade.Adapters.Postgres.RoleSettings;

internal sealed class RoleDefaultRow
{
    public string Role { get; set; } = "";

    public string Model { get; set; } = "";

    public string Effort { get; set; } = "";

    public int MaxTurns { get; set; }

    public decimal MaxBudgetUsd { get; set; }

    public int TimeoutSeconds { get; set; }
}
