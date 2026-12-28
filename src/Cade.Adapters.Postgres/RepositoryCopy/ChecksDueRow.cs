namespace Cade.Adapters.Postgres.RepositoryCopy;

internal sealed class ChecksDueRow
{
    public int Number { get; set; }

    public string HeadSha { get; set; } = "";
}
