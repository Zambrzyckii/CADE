using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using static Cade.Tests.Support.Verification.LadderSamples;

namespace Cade.Tests.Application.Verification.Ladder.Rungs;

public sealed class ArchitectureRungTests
{
    private readonly ArchitectureRung _rung = new();

    [Fact]
    public void Unconfigured_architecture_is_skipped()
    {
        var result = _rung.Evaluate(Evidence(checks: [Check("build")]));

        Assert.Equal("Architecture", _rung.Name);
        Assert.Equal(new RungResult("Architecture", RungStatus.Skipped, "not configured for this project", null, []), result);
    }

    [Fact]
    public void Failed_architecture_check_fails()
    {
        var project = SampleRun.Verification() with { Architecture = [new CheckCommand("layers", "true", 60)] };

        var result = _rung.Evaluate(Evidence(project, checks:
        [
            Check("build", CheckStatus.Failed, 2, "not mine"),
            Check("layers", CheckStatus.Failed, 1, "Domain references Adapters", CheckRung.Architecture),
        ]));

        Assert.Equal(RungStatus.Failed, result.Status);
        Assert.Equal("failed: layers (exit 1)", result.Summary);
        Assert.Equal("### layers\nDomain references Adapters", result.Details);
    }
}
