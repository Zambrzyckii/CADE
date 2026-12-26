using Cade.Domain.Runs;

namespace Cade.Application.Ports.Runs;

public interface IRunOutputStore
{
    Task<IRunOutput> OpenAsync(RunId run, CancellationToken ct);
}
