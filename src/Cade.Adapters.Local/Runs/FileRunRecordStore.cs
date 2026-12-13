using System.Text.Json;
using Cade.Adapters.Local.Storage;
using Cade.Application.Ports;
using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Runs;

internal sealed class FileRunRecordStore(RunDirectoryLayout layout, StorageLayout storage) : IRunRecordStore
{
    public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
    {
        var directory = layout.DirectoryFor(record.Identity.Run);
        storage.EnsureDataRoot();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, RunDirectoryLayout.RecordFile);
        await File.WriteAllTextAsync(
            path, JsonSerializer.Serialize(RunRecordDocument.From(record), RunRecordDocument.JsonOptions), ct);
        return path;
    }
}
