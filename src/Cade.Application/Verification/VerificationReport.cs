using Cade.Domain.Runs;

namespace Cade.Application.Verification;

public sealed record VerificationReport(RunId? VerifierRun, IReadOnlyList<RungResult> Rungs)
{
    public bool Passed => Rungs.All(rung => rung.Status != RungStatus.Failed);

    public IReadOnlyList<RungResult> Failures => [.. Rungs.Where(rung => rung.Status == RungStatus.Failed)];
}
