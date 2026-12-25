using Cade.Application.Panel;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface IPanelQueries
{
    /// <summary>
    /// The tasks that are Queued, in a leased state or Delivering. The one that entered its state first comes first.
    /// </summary>
    Task<IReadOnlyList<ActiveTaskRow>> ListActiveAsync(CancellationToken ct);

    /// <summary>The longest wait comes first.</summary>
    Task<IReadOnlyList<WaitingItem>> ListWaitingAsync(CancellationToken ct);

    /// <summary>The runs that started at or after the time, the newest first.</summary>
    Task<IReadOnlyList<RunRow>> ListRunsAsync(DateTimeOffset since, CancellationToken ct);

    /// <summary>
    /// The jobs of the newest nights with their runs and findings, one for each repository of a night, the newest first.
    /// IsWindowOver is true once the end of the window plus runLimit has passed, by the clock of the database.
    /// </summary>
    Task<IReadOnlyList<NightRow>> ListNightsAsync(int nights, TimeSpan runLimit, CancellationToken ct);

    /// <summary>The tasks whose state changed last, at most take.</summary>
    Task<IReadOnlyList<TaskRow>> ListTasksAsync(int take, CancellationToken ct);

    Task<TaskDetail?> FindTaskAsync(TaskKey task, CancellationToken ct);

    /// <summary>Null while the run works, because a run is recorded when it ends.</summary>
    Task<RunRow?> FindRunAsync(RunId run, CancellationToken ct);

    Task<IReadOnlySet<RunId>> EndedAmongAsync(IReadOnlyCollection<RunId> runs, CancellationToken ct);
}
