using Cade.Application.Verification;
using Cade.Domain.Planning;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Application.Intake;

/// <summary>
/// RunIds are in start order, and the other values are the latest that a run of the attempt stored.
/// SplitProblems belong to the latest refused split.
/// Only the plan run of an epic stores a split, so any other attempt leaves Split and SplitProblems null.
/// </summary>
public sealed record AttemptEvidence(
    IReadOnlyList<RunId> RunIds,
    VerificationReport? Verification,
    ReviewVerdict? Verdict,
    string? Question,
    SplitProposal? Split = null,
    IReadOnlyList<string>? SplitProblems = null);
