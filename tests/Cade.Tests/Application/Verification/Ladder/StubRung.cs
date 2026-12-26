using Cade.Application.Verification.Ladder;

namespace Cade.Tests.Application.Verification.Ladder;

internal sealed class StubRung(string name, RungStatus status, List<string>? calls = null) : ILadderRung
{
    public string Name => name;

    public RungResult Evaluate(LadderEvidence evidence)
    {
        calls?.Add(name);
        return new RungResult(name, status, status.ToString(), status == RungStatus.Failed ? "details" : null, []);
    }
}
