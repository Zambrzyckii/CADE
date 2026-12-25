using Cade.Domain.Agents;

namespace Cade.Domain.Findings;

public sealed record UncheckedTriage(IReadOnlyList<UncheckedVerdict> Verdicts) : IStructuredAnswer;
