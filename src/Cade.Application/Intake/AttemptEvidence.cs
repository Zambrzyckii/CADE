using Cade.Application.Verification;
using Cade.Domain.Planning;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Application.Intake;

// What runs.result holds for one attempt. RunIds lists the attempt's runs by start time. Verification is the latest
// stored report, Verdict the latest verdict, Question the latest question, Split the latest accepted split and
// SplitProblems the problems of the latest refused split of any run of the attempt. Only the plan run of an epic stores
// a split, so the evidence of any other attempt leaves both out.
public sealed record AttemptEvidence(
    IReadOnlyList<RunId> RunIds,
    VerificationReport? Verification,
    ReviewVerdict? Verdict,
    string? Question,
    SplitProposal? Split = null,
    IReadOnlyList<string>? SplitProblems = null);
