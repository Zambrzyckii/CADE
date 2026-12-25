using Cade.Application.Intake.Failures;
using Cade.Application.Ports.Runs;
using Cade.Application.Verification;
using Cade.Domain.Findings.Triage;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Intake.IntakeJobs;

internal sealed class NoEvidence : IRunEvidenceStore
{
    public Task<AttemptEvidence> ReadAttemptAsync(TaskKey task, int attempt, CancellationToken ct) =>
        Task.FromResult(new AttemptEvidence([], null, null, null));

    public Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task SaveQuestionAsync(RunId run, string question, CancellationToken ct) => throw new NotSupportedException();

    public Task SaveSplitAsync(RunId run, SplitAnswer answer, CancellationToken ct) => throw new NotSupportedException();

    public Task SaveTriageAsync(RunId run, TriageAnswer answer, CancellationToken ct) => throw new NotSupportedException();
}
