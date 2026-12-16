using Cade.Domain.Runs;

namespace Cade.Application.Verification.Ladder;

public sealed class VerificationLadder(IEnumerable<ILadderRung> rungs)
{
    private readonly ILadderRung[] _rungs = [.. rungs];

    public VerificationReport Evaluate(RunId? verifierRun, LadderEvidence evidence) =>
        new(verifierRun, [.. _rungs.Select(rung => rung.Evaluate(evidence))]);
}
