using Cade.Application.Ports;

namespace Cade.Tests.Worker.Commands;

internal sealed class RecordingMigrator : ISchemaMigrator
{
    public bool Ran { get; private set; }

    public Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct)
    {
        Ran = true;
        return Task.FromResult<IReadOnlyList<string>>([]);
    }
}
