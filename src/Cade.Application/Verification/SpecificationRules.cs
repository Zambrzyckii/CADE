namespace Cade.Application.Verification;

public sealed record SpecificationRules(IReadOnlyList<PathGlob> Scenarios, IReadOnlyList<PathGlob> Driver, string PendingFile);
