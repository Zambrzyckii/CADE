using Cade.Application.Night;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IFindingStore
{
    // Inserts one untriaged finding for each item in one transaction, in the order of the list.
    // Returns their keys in the same order.
    // An empty list writes nothing.
    // The run of every finding must be recorded before.
    Task<IReadOnlyList<FindingKey>> RecordAsync(IReadOnlyList<NewFinding> findings, CancellationToken ct);

    // The untriaged findings of the repository from every source and night, oldest first, at most take.
    Task<IReadOnlyList<FindingSummary>> UntriagedAsync(RepositoryId repository, int take, CancellationToken ct);

    // The number of untriaged findings of the repository, also those that UntriagedAsync leaves out.
    Task<int> UntriagedCountAsync(RepositoryId repository, CancellationToken ct);

    // The findings of the repository that were triaged at or after the time, the last triaged first, at most take.
    Task<IReadOnlyList<JudgedFinding>> TriagedSinceAsync(
        RepositoryId repository, DateTimeOffset since, int take, CancellationToken ct);

    // Writes the verdict of each finding in one transaction, and for a filed one also its open decision and its action.
    // Returns the number of filed findings.
    // The verdicts must be recorded on the triage run of the job before.
    // Throws InvalidOperationException and writes nothing when they are not, or when a finding already has a verdict.
    Task<int> ApplyTriageAsync(
        JobKey job, RunId triageRun, IReadOnlyList<TriagedFinding> findings, CancellationToken ct);
}
