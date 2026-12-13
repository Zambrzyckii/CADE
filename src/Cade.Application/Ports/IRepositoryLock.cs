using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface IRepositoryLock
{
    // Held until the returned handle is disposed. A crashed holder releases it.
    Task<IAsyncDisposable> AcquireAsync(RepositoryId repository, CancellationToken ct);
}
