using Cade.Application.Outbox;
using Cade.Application.Panel.Commands;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports.Panel;

public interface ICommandQueries
{
    Task<IReadOnlyDictionary<TaskKey, SentCommand>> LastSentAsync(IReadOnlyCollection<TaskKey> tasks, CancellationToken ct);

    Task<string?> FindCommandTextAsync(TaskKey task, int attempt, OutboxPurpose purpose, CancellationToken ct);

    Task<IReadOnlyList<TaskNote>> ListNotesAsync(TaskKey task, CancellationToken ct);
}
