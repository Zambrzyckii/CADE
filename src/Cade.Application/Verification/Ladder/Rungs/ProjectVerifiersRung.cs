using Cade.Application.Verification.Checks;

namespace Cade.Application.Verification.Ladder.Rungs;

public sealed class ProjectVerifiersRung : ILadderRung
{
    public const int MaxOutputBytesPerCheck = 8 * 1024;

    public string Name => "Verification";

    public RungResult Evaluate(LadderEvidence evidence) =>
        CheckRungResult.From(Name, [.. evidence.Checks.Where(check => check.Rung == CheckRung.Verifiers)]);
}
