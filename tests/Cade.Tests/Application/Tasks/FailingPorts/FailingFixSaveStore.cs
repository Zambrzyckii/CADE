using Cade.Application.Ports.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;

namespace Cade.Tests.Application.Tasks.FailingPorts;

internal sealed class FailingFixSaveStore(IRunRecordStore inner) : IRunRecordStore
{
    public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
    {
        var location = await inner.SaveAsync(record, ct);
        return record.Identity.Kind == RunKind.Fix ? throw new IOException("disk full") : location;
    }
}
