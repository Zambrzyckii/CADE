using Cade.Application.Verification;

namespace Cade.Application.Policy;

public sealed record NeverAloneRule(string Category, IReadOnlyList<PathGlob> Paths);
