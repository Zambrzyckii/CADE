using Cade.Application.Ports.Runs;
using Cade.Domain.Runs.Record;

namespace Cade.Tests.Application.Tasks.FailingPorts;

internal sealed class CancellingAfterSaveStore(IRunRecordStore inner, CancellationTokenSource stop) : IRunRecordStore
{
    public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
    {
        var location = await inner.SaveAsync(record, ct);
        await stop.CancelAsync();
        return location;
    }
}
