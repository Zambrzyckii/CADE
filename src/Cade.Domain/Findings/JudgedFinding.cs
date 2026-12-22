namespace Cade.Domain.Findings;

public sealed record JudgedFinding(FindingSummary Finding, FindingVerdict Verdict, string Reason);
