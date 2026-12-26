namespace Cade.Application.Verification.Ladder;

// A pure policy. It never throws for evidence it does not use.
public interface ILadderRung
{
    string Name { get; }

    RungResult Evaluate(LadderEvidence evidence);
}
