using Cade.Domain.Secrets;

namespace Cade.Adapters.Postgres.Connection;

public static class PostgresSecretKeys
{
    public static readonly SecretKey Password = SecretKey.Parse("POSTGRES_PASSWORD");
}
