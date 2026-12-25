using Cade.Application.Night;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IFindingStore
{
    /// <summary>
    /// Adds one untriaged finding for each item in one transaction and returns their keys in the order of the list.
    /// An empty list writes nothing.
    /// The run of every finding must be recorded before.
    /// </summary>
    Task<IReadOnlyList<FindingKey>> RecordAsync(IReadOnlyList<NewFinding> findings, CancellationToken ct);

    /// <summary>The untriaged findings of the repository from every source and night, oldest first, at most take.</summary>
    Task<IReadOnlyList<FindingSummary>> UntriagedAsync(RepositoryId repository, int take, CancellationToken ct);

    /// <summary>Counts also the untriaged findings that <see cref="UntriagedAsync"/> leaves out.</summary>
    Task<int> UntriagedCountAsync(RepositoryId repository, CancellationToken ct);

    /// <summary>
    /// The findings of the repository that were triaged at or after the time, the last triaged first, at most take.
    /// </summary>
    Task<IReadOnlyList<JudgedFinding>> TriagedSinceAsync(
        RepositoryId repository, DateTimeOffset since, int take, CancellationToken ct);

    /// <summary>
    /// Writes the verdict of each finding in one transaction, and for a filed one also its open decision and its action.
    /// Returns the number of filed findings.
    /// The verdicts must be recorded on the triage run of the job before.
    /// Throws InvalidOperationException and writes nothing when they are not, or when a finding already has a verdict.
    /// </summary>
    Task<int> ApplyTriageAsync(
        JobKey job, RunId triageRun, IReadOnlyList<TriagedFinding> findings, CancellationToken ct);
}
