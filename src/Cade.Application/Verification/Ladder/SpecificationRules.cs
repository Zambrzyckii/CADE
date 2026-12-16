using Cade.Application.Verification.Changes;

namespace Cade.Application.Verification.Ladder;

public sealed record SpecificationRules(IReadOnlyList<PathGlob> Scenarios, IReadOnlyList<PathGlob> Driver, string PendingFile);
