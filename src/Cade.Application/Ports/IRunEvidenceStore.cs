using Cade.Application.Intake;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IRunEvidenceStore
{
    // Sets result.verification of the run to the report and result.verifiedAt to the database's now().
    // InvalidOperationException "No run <id> exists." when no row matches.
    Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct);

    // Sets result.verdict, result.commit and result.recordedAt (the database's now()) of the review run. Same error.
    Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct);

    // Sets result.question and result.askedAt (the database's now()) of the run. Same error.
    Task SaveQuestionAsync(RunId run, string question, CancellationToken ct);

    // The runs of the task's attempt by start time, and the latest verification report, verdict and question that any of
    // them holds. A task or an attempt without runs gives empty evidence. A stored document that no longer passes the
    // domain's checks throws InvalidInputException.
    Task<AttemptEvidence> ReadAttemptAsync(long taskId, int attempt, CancellationToken ct);
}
