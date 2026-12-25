using Cade.Application.Ports.Runs;
using Cade.Domain.Runs.Record;

namespace Cade.Tests.Application.Tasks.FailingPorts;

internal sealed class FailingAfterSaveStore(IRunRecordStore inner) : IRunRecordStore
{
    public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
    {
        await inner.SaveAsync(record, ct);
        throw new IOException("disk full");
    }
}
