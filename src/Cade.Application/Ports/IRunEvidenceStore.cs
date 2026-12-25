using Cade.Application.Intake;
using Cade.Application.Verification;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface IRunEvidenceStore
{
    /// <summary>Throws InvalidOperationException when no run has the id.</summary>
    Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct);

    /// <summary>Throws InvalidOperationException when no run has the id.</summary>
    Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct);

    /// <summary>Throws InvalidOperationException when no run has the id.</summary>
    Task SaveQuestionAsync(RunId run, string question, CancellationToken ct);

    /// <summary>Throws InvalidOperationException when no run has the id.</summary>
    Task SaveSplitAsync(RunId run, SplitAnswer answer, CancellationToken ct);

    /// <summary>Throws InvalidOperationException when no run has the id.</summary>
    Task SaveTriageAsync(RunId run, TriageAnswer answer, CancellationToken ct);

    /// <summary>
    /// The runs of the attempt by start time, with the latest report, verdict, question, split and split problems among them.
    /// A task or an attempt without runs gives empty evidence.
    /// Throws StoredDataException naming the run when a stored run id, report, verdict or split cannot be read.
    /// </summary>
    Task<AttemptEvidence> ReadAttemptAsync(TaskKey task, int attempt, CancellationToken ct);
}
