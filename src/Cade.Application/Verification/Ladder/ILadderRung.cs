namespace Cade.Application.Verification.Ladder;

/// <summary>A pure policy. It never throws for evidence it does not use.</summary>
public interface ILadderRung
{
    string Name { get; }

    RungResult Evaluate(LadderEvidence evidence);
}
