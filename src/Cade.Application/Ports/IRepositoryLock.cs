using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface IRepositoryLock
{
    /// <summary>Held until the returned handle is disposed. A crashed holder releases it.</summary>
    Task<IAsyncDisposable> AcquireAsync(RepositoryId repository, CancellationToken ct);
}
