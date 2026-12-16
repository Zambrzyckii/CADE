using Cade.Application.Verification.Checks;

namespace Cade.Application.Verification.Ladder.Rungs;

public sealed class ArchitectureRung : ILadderRung
{
    public const string RungName = "Architecture";

    public string Name => RungName;

    public RungResult Evaluate(LadderEvidence evidence) =>
        evidence.Project.Architecture.Count == 0
            ? new RungResult(Name, RungStatus.Skipped, "not configured for this project", null, [])
            : CheckRungResult.From(Name, [.. evidence.Checks.Where(check => check.Rung == CheckRung.Architecture)]);
}
