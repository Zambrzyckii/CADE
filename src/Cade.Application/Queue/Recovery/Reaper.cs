using Cade.Application.Ports.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Queue.Recovery;

public sealed class Reaper(ITaskQueue queue, ILogger<Reaper> logger)
{
    public async Task<int> ReapOnceAsync(CancellationToken ct)
    {
        var reaped = await queue.ReapAsync(ct);
        foreach (var task in reaped)
        {
            Log.TaskReaped(logger, task.Key, task.State);
        }

        return reaped.Count;
    }
}
