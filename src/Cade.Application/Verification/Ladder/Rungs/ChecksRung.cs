using Cade.Application.Verification.Checks;

namespace Cade.Application.Verification.Ladder.Rungs;

public sealed class ChecksRung : ILadderRung
{
    public const int MaxOutputBytesPerCheck = 8 * 1024;

    public const string RungName = "Checks";

    public string Name => RungName;

    public RungResult Evaluate(LadderEvidence evidence) =>
        CheckRungResult.From(Name, [.. evidence.Checks.Where(check => check.Rung == CheckRung.Checks)]);
}
