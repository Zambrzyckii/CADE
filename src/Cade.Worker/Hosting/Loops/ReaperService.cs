using Cade.Application.Queue;
using Cade.Application.Queue.Recovery;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting.Loops;

internal sealed class ReaperService(Reaper reaper, IOptions<QueueOptions> options, ILogger<ReaperService> logger)
    : PollingService("reaper", TimeSpan.FromSeconds(options.Value.ReaperPollSeconds), logger)
{
    private readonly TimeSpan _waitAfterFailure = TimeSpan.FromSeconds(options.Value.PollSeconds);

    protected override Task TickAsync(CancellationToken ct) => reaper.ReapOnceAsync(ct);

    protected override TimeSpan WaitAfter(bool failed) => failed ? _waitAfterFailure : base.WaitAfter(failed);
}
