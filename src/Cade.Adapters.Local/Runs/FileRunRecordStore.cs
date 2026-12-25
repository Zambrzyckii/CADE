using System.Text.Json;
using Cade.Adapters.Local.Storage;
using Cade.Application.Ports.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;

namespace Cade.Adapters.Local.Runs;

internal sealed class FileRunRecordStore(RunDirectoryLayout layout, StorageLayout storage) : IRunRecordStore
{
    public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
    {
        storage.EnsureDataRoot();
        var directory = layout.Ensure(record.Identity.Run);
        var path = Path.Combine(directory, RunDirectoryLayout.RecordFile);
        await File.WriteAllTextAsync(
            path, JsonSerializer.Serialize(RunRecordDocument.From(record), RunRecordDocument.JsonOptions), ct);
        return path;
    }
}
