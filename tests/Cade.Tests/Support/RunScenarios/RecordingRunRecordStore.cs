using System.Runtime.Versioning;
using Cade.Application.Ports.Runs;
using Cade.Domain.Runs.Record;

namespace Cade.Tests.Support.RunScenarios;

[SupportedOSPlatform("linux")]
internal sealed class RecordingRunRecordStore(IRunRecordStore inner, RunScenario scenario) : IRunRecordStore
{
    public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
    {
        var location = await inner.SaveAsync(record, ct);
        scenario.SavedRecord = record;
        scenario.SavedRecordLocation = location;
        return location;
    }
}
