using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IRunResultStore
{
    // Sets result.verification of the run to the report and result.verifiedAt to the database's now().
    // InvalidOperationException "No run <id> exists." when no row matches.
    Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct);

    // Sets result.verdict, result.commit and result.recordedAt (the database's now()) of the review run. Same error.
    Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct);
}
