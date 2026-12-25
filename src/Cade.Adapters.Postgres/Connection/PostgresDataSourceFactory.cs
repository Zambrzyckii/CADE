using Cade.Adapters.Postgres.Identities;
using Cade.Domain.Secrets;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres.Connection;

internal static class PostgresDataSourceFactory
{
    public static NpgsqlDataSource Create(PostgresOptions options, SecretSet databaseSecrets)
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        IdentityTypeHandlers.Register();
        var builder = new NpgsqlConnectionStringBuilder(options.ConnectionString)
        {
            Password = databaseSecrets.Get(PostgresSecretKeys.Password).Value,
        };
        return NpgsqlDataSource.Create(builder);
    }
}
