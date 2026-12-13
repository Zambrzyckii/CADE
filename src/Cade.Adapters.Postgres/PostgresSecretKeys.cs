using Cade.Domain.Secrets;

namespace Cade.Adapters.Postgres;

public static class PostgresSecretKeys
{
    public static readonly SecretKey Password = SecretKey.Parse("POSTGRES_PASSWORD");
}
