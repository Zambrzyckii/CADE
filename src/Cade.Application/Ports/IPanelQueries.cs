using Cade.Application.Panel;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface IPanelQueries
{
    // The tasks in the state queued, in a leased state or in the state delivering.
    // The one that entered its state first comes first.
    Task<IReadOnlyList<ActiveTaskRow>> ListActiveAsync(CancellationToken ct);

    // Everything that waits for the owner, the longest wait first.
    Task<IReadOnlyList<WaitingItem>> ListWaitingAsync(CancellationToken ct);

    // The runs that started at or after the time, the newest first.
    Task<IReadOnlyList<RunRow>> ListRunsAsync(DateTimeOffset since, CancellationToken ct);

    // The jobs of the newest nights with their runs and findings, one for each repository of a night, the newest first.
    // IsWindowOver is true once the end of the window plus runLimit has passed, by the clock of the database.
    Task<IReadOnlyList<NightRow>> ListNightsAsync(int nights, TimeSpan runLimit, CancellationToken ct);

    // The tasks whose state changed last, at most take.
    Task<IReadOnlyList<TaskRow>> ListTasksAsync(int take, CancellationToken ct);

    Task<TaskDetail?> FindTaskAsync(TaskKey task, CancellationToken ct);

    // Null while the run works, because its row is written when it ends.
    Task<RunRow?> FindRunAsync(RunId run, CancellationToken ct);

    // Those of the runs that have a row.
    Task<IReadOnlySet<RunId>> EndedAmongAsync(IReadOnlyCollection<RunId> runs, CancellationToken ct);
}
