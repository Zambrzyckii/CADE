using Cade.Application.Verification.Changes;

namespace Cade.Application.Policy;

public sealed record NeverAloneRule(string Category, IReadOnlyList<PathGlob> Paths);
