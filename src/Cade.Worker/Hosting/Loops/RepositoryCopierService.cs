using Cade.Application.RepositoryCopy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting.Loops;

internal sealed class RepositoryCopierService(
    RepositoryCopier copier, IOptions<RepositoryCopyOptions> options, ILogger<RepositoryCopierService> logger)
    : PollingService("repository copier", TimeSpan.FromSeconds(options.Value.PollSeconds), logger)
{
    protected override Task TickAsync(CancellationToken ct) => copier.CopyOnceAsync(ct);
}
