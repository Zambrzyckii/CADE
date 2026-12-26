using System.Reflection;
using Cade.Adapters.Postgres.Connection;
using Cade.Application.Ports;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cade.Adapters.Postgres.Schema;

internal sealed class PostgresSchemaMigrator(NpgsqlDataSource db, ILogger<PostgresSchemaMigrator> logger) : ISchemaMigrator
{
    private const long AdvisoryLockKey = 7036915;
    private const string ResourcePrefix = "Cade.Adapters.Postgres.Migrations.";
    private const string ResourceSuffix = ".sql";

    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await connection.ExecuteAsync(
            """select pg_advisory_xact_lock(@key)""", new { key = AdvisoryLockKey }, transaction, ct);
        await connection.ExecuteAsync(
            """
            create table if not exists schema_migrations (
                name text primary key,
                applied_at timestamptz not null default now()
            )
            """,
            args: null,
            transaction,
            ct);
        var known = (await connection.QueryAsync<string>(
            """select name from schema_migrations""", args: null, transaction, ct)).ToHashSet(StringComparer.Ordinal);

        var applied = new List<string>();
        foreach (var (name, script) in ReadMigrations().Where(migration => !known.Contains(migration.Name)))
        {
            await connection.ExecuteAsync(script, args: null, transaction, ct);
            await connection.ExecuteAsync(
                """insert into schema_migrations (name) values (@name)""", new { name }, transaction, ct);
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
            .Where(IsMigration)
            .Select(resource => (Name: resource[ResourcePrefix.Length..], Resource: resource))
            .OrderBy(migration => migration.Name, StringComparer.Ordinal)
            .Select(migration => (migration.Name, ReadResource(assembly, migration.Resource)));
    }

    private static bool IsMigration(string resource)
    {
        if (!resource.StartsWith(ResourcePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        return resource.EndsWith(ResourceSuffix, StringComparison.Ordinal);
    }

    private static string ReadResource(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The embedded migration '{resource}' cannot be read.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
