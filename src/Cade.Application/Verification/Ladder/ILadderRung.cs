namespace Cade.Application.Verification.Ladder;

// A pure policy. It never throws for evidence it does not use. A new rung is one class and one registration line.
public interface ILadderRung
{
    string Name { get; }

    RungResult Evaluate(LadderEvidence evidence);
}
