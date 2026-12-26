using Cade.Application.Intake.Failures;
using Cade.Application.Verification;
using Cade.Domain.Findings.Triage;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports.Runs;

public interface IRunEvidenceStore
{
    Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct);

    Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct);

    Task SaveQuestionAsync(RunId run, string question, CancellationToken ct);

    Task SaveSplitAsync(RunId run, SplitAnswer answer, CancellationToken ct);

    Task SaveTriageAsync(RunId run, TriageAnswer answer, CancellationToken ct);

    Task<AttemptEvidence> ReadAttemptAsync(TaskKey task, int attempt, CancellationToken ct);
}
