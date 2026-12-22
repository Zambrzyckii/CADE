using Cade.Domain.Agents;

namespace Cade.Domain.Findings;

// The triage as the agent returned it, which only follows the shape of the answer. TriageAnswer.Create compares it with the
// findings CADE sent.
public sealed record UncheckedTriage(IReadOnlyList<UncheckedVerdict> Verdicts) : IStructuredAnswer;
