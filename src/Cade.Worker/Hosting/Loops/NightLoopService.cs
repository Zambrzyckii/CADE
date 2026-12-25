using Cade.Application.Night;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting.Loops;

internal sealed class NightLoopService(
    NightLoop loop, StartupSignal startup, IOptions<NightOptions> options, ILogger<NightLoopService> logger)
    : PollingService("night loop", TimeSpan.FromSeconds(options.Value.PollSeconds), logger)
{
    protected override async Task TickAsync(CancellationToken ct)
    {
        await startup.Swept.WaitAsync(ct);
        await loop.TickAsync(ct);
    }
}
