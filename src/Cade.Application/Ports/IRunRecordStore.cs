using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IRunRecordStore
{
    Task<string> SaveAsync(RunRecord record, CancellationToken ct);
}
