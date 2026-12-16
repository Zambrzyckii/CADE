using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Runs;

namespace Cade.Application.Verification;

public sealed record VerificationReport(RunId? VerifierRun, IReadOnlyList<RungResult> Rungs)
{
    public bool Passed => Rungs.All(rung => rung.Status != RungStatus.Failed);

    public IReadOnlyList<RungResult> Failures => [.. Rungs.Where(rung => rung.Status == RungStatus.Failed)];

    // Rewrites every text a reader sees, which is the summary, the details and each fired entry. Names and statuses stay.
    public VerificationReport Redacted(Func<string, string> redact) => this with
    {
        Rungs =
        [
            .. Rungs.Select(rung => rung with
            {
                Summary = redact(rung.Summary),
                Details = rung.Details is null ? null : redact(rung.Details),
                Fired = [.. rung.Fired.Select(redact)]
            })
        ]
    };
}
