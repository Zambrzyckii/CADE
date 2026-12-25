using Cade.Domain.Agents;

namespace Cade.Domain.Findings.Triage;

public sealed record UncheckedTriage(IReadOnlyList<UncheckedVerdict> Verdicts) : IStructuredAnswer;
