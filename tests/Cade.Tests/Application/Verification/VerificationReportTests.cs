using Cade.Application.Verification;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Secrets;

namespace Cade.Tests.Application.Verification;

public sealed class VerificationReportTests
{
    [Fact]
    public void Redacted_rewrites_summary_details_and_fired_and_keeps_the_rest()
    {
        var token = "ghp_" + new string('Z', 30);
        var secrets = new SecretSet([new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), "github-value")]);
        var report = new VerificationReport(
            null,
            [
                new RungResult("Verification", RungStatus.Failed, "failed: github-value", $"out {token}\ngithub-value", []),
                new RungResult("Integrity", RungStatus.Recorded, "rules fired", null, [$"rule ({token})", "plain"])
            ]);

        var redacted = report.Redacted(secrets.Redact);

        Assert.Equal("failed: ***", redacted.Rungs[0].Summary);
        Assert.Equal("out ***\n***", redacted.Rungs[0].Details);
        Assert.Equal(RungStatus.Failed, redacted.Rungs[0].Status);
        Assert.Null(redacted.Rungs[1].Details);
        Assert.Equal(["rule (***)", "plain"], redacted.Rungs[1].Fired);
        Assert.False(redacted.Passed);
    }
}
