using Cade.Application.Night.Triage;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Ports.Night;

public interface IFindingStore
{
    /// <summary>The run of every finding must be recorded before.</summary>
    Task<IReadOnlyList<FindingKey>> RecordAsync(IReadOnlyList<NewFinding> findings, CancellationToken ct);

    Task<IReadOnlyList<FindingSummary>> UntriagedAsync(RepositoryId repository, int take, CancellationToken ct);

    Task<int> UntriagedCountAsync(RepositoryId repository, CancellationToken ct);

    /// <summary>since is inclusive.</summary>
    Task<IReadOnlyList<JudgedFinding>> TriagedSinceAsync(
        RepositoryId repository, DateTimeOffset since, int take, CancellationToken ct);

    /// <summary>The verdicts must be recorded on the triage run of the job before.</summary>
    Task<int> ApplyTriageAsync(
        JobKey job, RunId triageRun, IReadOnlyList<TriagedFinding> findings, CancellationToken ct);
}
