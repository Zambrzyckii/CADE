namespace Cade.Adapters.Postgres;

public sealed class PostgresOptions
{
    public const string SectionName = "Cade:Postgres";

    public string ConnectionString { get; set; } = "";
}
