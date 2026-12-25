namespace Cade.Application.Ports;

public interface ISchemaMigrator
{
    Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct);
}
