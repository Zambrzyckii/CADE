using System.Text;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using static Cade.Tests.Support.LadderSamples;

namespace Cade.Tests.Application;

public sealed class ProjectVerifiersRungTests
{
    private readonly ProjectVerifiersRung _rung = new();

    [Fact]
    public void Passing_checks_pass()
    {
        var result = _rung.Evaluate(Evidence(checks: [Check("build"), Check("tests")]));

        Assert.Equal("Verification", _rung.Name);
        Assert.Equal(new RungResult("Verification", RungStatus.Passed, "passed: build, tests", null, []), result);
    }

    [Fact]
    public void Failed_and_timed_out_checks_fail_with_their_output()
    {
        var bigOutput = string.Join('\n', Enumerable.Range(1, 2000).Select(number => $"line {number:D4} " + new string('x', 20)));
        var result = _rung.Evaluate(Evidence(checks:
        [
            Check("build"),
            Check("tests", CheckStatus.Failed, 1, "boom"),
            Check("web", CheckStatus.TimedOut, null, bigOutput),
        ]));

        Assert.Equal(RungStatus.Failed, result.Status);
        Assert.Equal("failed: tests (exit 1), web (timed out)", result.Summary);
        Assert.Empty(result.Fired);
        var sections = result.Details!.Split("\n\n### ");
        Assert.Equal("### tests\nboom", sections[0]);
        Assert.StartsWith("web\n", sections[1]);
        var tail = sections[1]["web\n".Length..];
        Assert.True(Encoding.UTF8.GetByteCount(tail) <= ProjectVerifiersRung.MaxOutputBytesPerCheck);
        Assert.True(Encoding.UTF8.GetByteCount(tail) > ProjectVerifiersRung.MaxOutputBytesPerCheck - 60);
        Assert.EndsWith("line 2000 " + new string('x', 20), tail);
        Assert.Equal(bigOutput.Split('\n')[^tail.Split('\n').Length..], tail.Split('\n'));
        Assert.DoesNotContain("### build", result.Details);
    }

    [Fact]
    public void Architecture_checks_are_not_counted()
    {
        var result = _rung.Evaluate(Evidence(checks:
        [
            Check("build"),
            Check("layers", CheckStatus.Failed, 1, "violation", CheckRung.Architecture),
        ]));

        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Equal("passed: build", result.Summary);
    }
}
