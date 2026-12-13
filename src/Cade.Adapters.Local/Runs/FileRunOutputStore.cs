using Cade.Adapters.Local.Storage;
using Cade.Application.Ports;
using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Runs;

internal sealed class FileRunOutputStore(RunDirectoryLayout layout, StorageLayout storage) : IRunOutputStore
{
    public Task<IRunOutput> OpenAsync(RunId run, CancellationToken ct)
    {
        var directory = layout.DirectoryFor(run);
        storage.EnsureDataRoot();
        Directory.CreateDirectory(directory);
        return Task.FromResult<IRunOutput>(new FileRunOutput(
            new StreamWriter(Path.Combine(directory, RunDirectoryLayout.TranscriptFile)) { AutoFlush = true },
            new StreamWriter(Path.Combine(directory, RunDirectoryLayout.StderrFile)) { AutoFlush = true }));
    }
}
