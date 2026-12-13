using Cade.Application.Ports;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Queue;

public sealed class Reaper(ITaskQueue queue, ILogger<Reaper> logger)
{
    public async Task<int> ReapOnceAsync(CancellationToken ct)
    {
        var reaped = await queue.ReapAsync(ct);
        foreach (var task in reaped)
        {
            Log.TaskReaped(logger, task.TaskId, task.State);
        }

        return reaped.Count;
    }
}
