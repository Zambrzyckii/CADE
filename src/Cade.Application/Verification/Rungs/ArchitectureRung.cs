namespace Cade.Application.Verification.Rungs;

public sealed class ArchitectureRung : ILadderRung
{
    public string Name => "Architecture";

    public RungResult Evaluate(LadderEvidence evidence) =>
        evidence.Project.Architecture.Count == 0
            ? new RungResult(Name, RungStatus.Skipped, "not configured for this project", null, [])
            : CheckRungResult.From(Name, [.. evidence.Checks.Where(check => check.Rung == CheckRung.Architecture)]);
}
