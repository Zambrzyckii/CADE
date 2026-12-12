using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IRunOutputStore
{
    Task<IRunOutput> OpenAsync(RunId run, CancellationToken ct);
}
