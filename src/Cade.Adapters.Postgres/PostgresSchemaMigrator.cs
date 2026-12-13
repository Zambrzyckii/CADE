using System.Reflection;
using Cade.Application.Ports;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cade.Adapters.Postgres;

internal sealed class PostgresSchemaMigrator(NpgsqlDataSource db, ILogger<PostgresSchemaMigrator> logger) : ISchemaMigrator
{
    private const long AdvisoryLockKey = 7036915;
    private const string ResourcePrefix = "Cade.Adapters.Postgres.Migrations.";
    private const string ResourceSuffix = ".sql";

    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await connection.ExecuteAsync(new CommandDefinition(
            """select pg_advisory_xact_lock(@key)""", new { key = AdvisoryLockKey }, transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(
            """
            create table if not exists schema_migrations (
                name text primary key,
                applied_at timestamptz not null default now()
            )
            """,
            transaction: transaction,
            cancellationToken: ct));
        var known = (await connection.QueryAsync<string>(new CommandDefinition(
            """select name from schema_migrations""", transaction: transaction, cancellationToken: ct))).ToHashSet(StringComparer.Ordinal);

        var applied = new List<string>();
        foreach (var (name, script) in ReadMigrations().Where(migration => !known.Contains(migration.Name)))
        {
            await connection.ExecuteAsync(new CommandDefinition(script, transaction: transaction, cancellationToken: ct));
            await connection.ExecuteAsync(new CommandDefinition(
                """insert into schema_migrations (name) values (@name)""", new { name }, transaction, cancellationToken: ct));
            applied.Add(name);
        }

        await transaction.CommitAsync(ct);
        foreach (var name in applied)
        {
            Log.MigrationApplied(logger, name);
        }

        return applied;
    }

    private static IEnumerable<(string Name, string Script)> ReadMigrations()
    {
        var assembly = typeof(PostgresSchemaMigrator).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(resource => resource.StartsWith(ResourcePrefix, StringComparison.Ordinal)
                && resource.EndsWith(ResourceSuffix, StringComparison.Ordinal))
            .Select(resource => (Name: resource[ResourcePrefix.Length..], Resource: resource))
            .OrderBy(migration => migration.Name, StringComparer.Ordinal)
            .Select(migration => (migration.Name, ReadResource(assembly, migration.Resource)));
    }

    private static string ReadResource(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The embedded migration '{resource}' cannot be read.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
