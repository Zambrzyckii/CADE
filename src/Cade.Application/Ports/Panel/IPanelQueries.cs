using Cade.Application.Panel;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports.Panel;

public interface IPanelQueries
{
    Task<IReadOnlyList<ActiveTaskRow>> ListActiveAsync(CancellationToken ct);

    Task<IReadOnlyList<WaitingItem>> ListWaitingAsync(CancellationToken ct);

    /// <summary>since is inclusive and compares the start of a run.</summary>
    Task<IReadOnlyList<RunRow>> ListRunsAsync(DateTimeOffset since, CancellationToken ct);

    Task<IReadOnlyList<NightRow>> ListNightsAsync(int nights, TimeSpan runLimit, CancellationToken ct);

    Task<IReadOnlyList<TaskRow>> ListTasksAsync(int take, CancellationToken ct);

    Task<TaskDetail?> FindTaskAsync(TaskKey task, CancellationToken ct);

    /// <summary>Null while the run works, because a run is recorded when it ends.</summary>
    Task<RunRow?> FindRunAsync(RunId run, CancellationToken ct);

    Task<IReadOnlySet<RunId>> EndedAmongAsync(IReadOnlyCollection<RunId> runs, CancellationToken ct);
}
