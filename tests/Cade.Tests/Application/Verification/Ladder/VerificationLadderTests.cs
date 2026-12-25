using Cade.Application;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Runs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static Cade.Tests.Support.Verification.LadderSamples;

namespace Cade.Tests.Application.Verification.Ladder;

public sealed class VerificationLadderTests
{
    private sealed class StubRung(string name, RungStatus status, List<string>? calls = null) : ILadderRung
    {
        public string Name => name;

        public RungResult Evaluate(LadderEvidence evidence)
        {
            calls?.Add(name);
            return new RungResult(name, status, status.ToString(), status == RungStatus.Failed ? "details" : null, []);
        }
    }

    private static readonly RunId Verifier =
        RunId.For(SampleRun.Task().Id, new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero), RunRole.Verifier, 1);

    [Fact]
    public void Rungs_run_in_registration_order()
    {
        var calls = new List<string>();
        var ladder = new VerificationLadder(
        [
            new StubRung("first", RungStatus.Passed, calls),
            new StubRung("second", RungStatus.Recorded, calls),
            new StubRung("third", RungStatus.Skipped, calls),
        ]);

        var report = ladder.Evaluate(Verifier, Evidence());

        Assert.Equal(["first", "second", "third"], calls);
        Assert.Equal(["first", "second", "third"], report.Rungs.Select(rung => rung.Rung));
        Assert.Equal(Verifier, report.VerifierRun);
    }

    [Fact]
    public void Every_rung_runs_after_a_failure()
    {
        var calls = new List<string>();
        var ladder = new VerificationLadder(
            [new StubRung("first", RungStatus.Failed, calls), new StubRung("second", RungStatus.Passed, calls)]);

        var report = ladder.Evaluate(null, Evidence());

        Assert.Equal(["first", "second"], calls);
        Assert.Equal(2, report.Rungs.Count);
        Assert.Null(report.VerifierRun);
    }

    [Fact]
    public void Report_fails_when_any_rung_fails_and_lists_every_failure()
    {
        var ladder = new VerificationLadder(
        [
            new StubRung("a", RungStatus.Failed),
            new StubRung("b", RungStatus.Passed),
            new StubRung("c", RungStatus.Failed),
        ]);

        var report = ladder.Evaluate(Verifier, Evidence());

        Assert.False(report.Passed);
        Assert.Equal(["a", "c"], report.Failures.Select(rung => rung.Rung));
    }

    [Fact]
    public void Recorded_and_skipped_rungs_do_not_fail_the_report()
    {
        var ladder = new VerificationLadder(
            [
                new StubRung("a", RungStatus.Passed),
                new StubRung("b", RungStatus.Recorded),
                new StubRung("c", RungStatus.Skipped)
            ]);

        var report = ladder.Evaluate(Verifier, Evidence());

        Assert.True(report.Passed);
        Assert.Empty(report.Failures);
    }

    [Fact]
    public void Composed_ladder_has_the_documented_order()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cade:Agent:Model"] = "claude-sonnet-5-5",
                ["Cade:Agent:Effort"] = "high",
                ["Cade:Agent:MaxTurns"] = "30",
                ["Cade:Agent:MaxBudgetUsd"] = "2",
                ["Cade:Agent:TimeoutSeconds"] = "60",
                ["Cade:Sandbox:Image"] = TestImages.FakeClaude,
                ["Cade:Sandbox:MemoryBytes"] = "536870912",
                ["Cade:Sandbox:Cpus"] = "1",
            })
            .Build();
        using var provider = new ServiceCollection().AddLogging().AddCadeApplication(configuration).BuildServiceProvider();

        var rungs = provider.GetServices<ILadderRung>().ToArray();
        var report = provider.GetRequiredService<VerificationLadder>().Evaluate(Verifier, Evidence(checks: [Check("ok")]));

        Assert.Equal(
            [
                typeof(ChecksRung), typeof(IntegrityRung), typeof(SizeLimitRung), typeof(SpecificationGateRung),
                typeof(ArchitectureRung),
            ],
            rungs.Select(rung => rung.GetType()));
        Assert.Equal(
            ["Checks", "Integrity", "Size limit", "Specification gate", "Architecture"], report.Rungs.Select(rung => rung.Rung));
    }
}
