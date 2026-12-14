namespace Cade.Application.Verification;

public sealed record ProjectVerification(
    string Project,
    IReadOnlyList<CheckCommand> Verifiers,
    IReadOnlyList<CheckCommand> Architecture,
    IReadOnlyList<PathGlob> TestFiles,
    SizeLimit SizeLimit,
    IntegrityRules Integrity,
    SpecificationRules? Specification,
    ReviewDiffRules Review);
