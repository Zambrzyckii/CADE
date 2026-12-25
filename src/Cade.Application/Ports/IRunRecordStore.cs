using Cade.Domain.Runs.Record;

namespace Cade.Application.Ports;

public interface IRunRecordStore
{
    Task<string> SaveAsync(RunRecord record, CancellationToken ct);
}
