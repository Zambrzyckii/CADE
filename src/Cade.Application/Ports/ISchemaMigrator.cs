namespace Cade.Application.Ports;

public interface ISchemaMigrator
{
    // Applies every migration the database lacks, in name order, once even when two processes call it at once.
    // Returns the names it applied.
    Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct);
}
