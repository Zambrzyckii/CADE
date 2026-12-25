using Cade.Application.Ports;

namespace Cade.Tests.Worker.Hosting;

internal sealed class FailingMigrator(Exception exception) : ISchemaMigrator
{
    public Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct) =>
        Task.FromException<IReadOnlyList<string>>(exception);
}
