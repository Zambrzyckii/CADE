using Cade.Application.Panel.Commands;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports.Panel;

public interface ICommandQueries
{
    Task<IReadOnlyDictionary<TaskKey, SentCommand>> LastSentAsync(IReadOnlyCollection<TaskKey> tasks, CancellationToken ct);
}
