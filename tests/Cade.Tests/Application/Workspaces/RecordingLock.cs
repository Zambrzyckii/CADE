using Cade.Application.Ports.Repositories;
using Cade.Domain.Repositories;

namespace Cade.Tests.Application.Workspaces;

internal sealed class RecordingLock(List<string> events) : IRepositoryLock
{
    public Task<IAsyncDisposable> AcquireAsync(RepositoryId repository, CancellationToken ct)
    {
        events.Add($"acquire {repository}");
        return Task.FromResult<IAsyncDisposable>(new RecordingLockHandle(events));
    }
}
