using Cade.Domain.Findings;

namespace Cade.Application.Ports;

public interface IFindingStore
{
    // Inserts one untriaged finding for each item in one transaction, in the order of the list.
    // Returns their keys in the same order.
    // An empty list writes nothing.
    // The run of every finding must be recorded before.
    Task<IReadOnlyList<FindingKey>> RecordAsync(IReadOnlyList<NewFinding> findings, CancellationToken ct);
}
