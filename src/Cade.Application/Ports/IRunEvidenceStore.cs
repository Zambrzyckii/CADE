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
    // Sets result.verification of the run to the report and result.verifiedAt to the database's now().
    // InvalidOperationException "No run <id> exists." when no row matches.
    Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct);

    // Sets result.verdict, result.commit and result.recordedAt (the database's now()) of the review run. Same error.
    Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct);

    // Sets result.question and result.askedAt (the database's now()) of the run. Same error.
    Task SaveQuestionAsync(RunId run, string question, CancellationToken ct);

    // Sets result.split (the proposal document) or result.splitProblems, and result.recordedAt (the database's now()) of
    // the plan run. Same error.
    Task SaveSplitAsync(RunId run, SplitAnswer answer, CancellationToken ct);

    // Sets result.triage (the items) or result.triageProblems, and result.recordedAt (the database's now()) of the triage
    // run. Same error.
    Task SaveTriageAsync(RunId run, TriageAnswer answer, CancellationToken ct);

    // The runs of the task's attempt by start time, and the latest verification report, verdict, question, split and split
    // problems that any of them holds. A task or an attempt without runs gives empty evidence. A stored run id,
    // verification report, verdict or split that cannot be read throws StoredDataException with the table runs and the run
    // id of the row.
    Task<AttemptEvidence> ReadAttemptAsync(TaskKey task, int attempt, CancellationToken ct);
}
