namespace Cade.Adapters.Postgres.RepositoryCopy;

internal sealed class CopyStateRow
{
    public DateTime? ReadAt { get; set; }

    public DateTime? FullReadAt { get; set; }
}
