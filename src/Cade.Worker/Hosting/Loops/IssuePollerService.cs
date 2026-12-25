using Cade.Application.Intake;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting.Loops;

internal sealed class IssuePollerService(IssuePoller poller, IOptions<IntakeOptions> options, ILogger<IssuePollerService> logger)
    : PollingService("issue poller", TimeSpan.FromSeconds(options.Value.PollSeconds), logger)
{
    protected override Task TickAsync(CancellationToken ct) => poller.PollOnceAsync(ct);
}
