namespace Cade.Adapters.Postgres.Delivery;

internal sealed class BlockedRow
{
    public string TaskSlug { get; set; } = "";

    public string DependencySlug { get; set; } = "";
}
