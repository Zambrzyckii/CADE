using Cade.Application.Verification;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Application.Intake;

// What runs.result holds for one attempt. RunIds lists the attempt's runs by start time. Verification is the latest
// stored report, Verdict the latest verdict and Question the latest question of any run of the attempt.
public sealed record AttemptEvidence(
    IReadOnlyList<RunId> RunIds, VerificationReport? Verification, ReviewVerdict? Verdict, string? Question);
