namespace Cade.Application.Ports;

public interface ISchemaMigrator
{
    /// <summary>
    /// Applies every migration the database lacks, in name order, once even when two processes call it at once.
    /// Returns the names it applied.
    /// </summary>
    Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct);
}
