namespace Cade.Adapters.Postgres.Connection;

public sealed class PostgresOptions
{
    public const string SectionName = "Cade:Postgres";

    public string ConnectionString { get; set; } = "";
}
