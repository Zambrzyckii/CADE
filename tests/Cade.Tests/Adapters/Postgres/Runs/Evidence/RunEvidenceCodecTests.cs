using System.Text.Json;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Verification;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Errors;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Postgres.Runs.Evidence;

public sealed class RunEvidenceCodecTests
{
    private const string Run = "t1-20261212120000";

    private static readonly RunId VerifierRun =
        RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero), RunRole.Verifier, 1);

    [Fact]
    public void Rung_status_names_are_snake_case()
    {
        var report = new VerificationReport(
            VerifierRun,
            [
                new RungResult("Verification", RungStatus.Passed, "passed", null, []),
                new RungResult("Verification", RungStatus.Failed, "failed: tests (exit 1)", "### tests\nboom", []),
                new RungResult("Architecture", RungStatus.Skipped, "not configured for this project", null, []),
                new RungResult("Integrity", RungStatus.Recorded, "recorded", null, ["skip (a.cs)"]),
            ]);

        using var json = JsonDocument.Parse(RunEvidenceCodec.Serialize(report));

        var root = json.RootElement;
        Assert.Equal("t1-20261212120000-verify-1", root.GetProperty("verifierRun").GetString());
        Assert.False(root.GetProperty("passed").GetBoolean());
        var rungs = root.GetProperty("rungs");
        Assert.Equal(
            ["passed", "failed", "skipped", "recorded"],
            rungs.EnumerateArray().Select(rung => rung.GetProperty("status").GetString()));
        Assert.Equal("### tests\nboom", rungs[1].GetProperty("details").GetString());
        Assert.Equal(["skip (a.cs)"], rungs[3].GetProperty("fired").EnumerateArray().Select(fired => fired.GetString()));
    }

    [Fact]
    public void Report_replaces_a_NUL_character_in_every_string()
    {
        var report = new VerificationReport(
            VerifierRun,
            [new RungResult("Ver\0ification", RungStatus.Failed, "sum\0mary", "det\0ails", ["fi\0red"])]);

        var text = RunEvidenceCodec.Serialize(report);

        Assert.DoesNotContain("\\u0000", text);
        using var json = JsonDocument.Parse(text);
        var rung = json.RootElement.GetProperty("rungs")[0];
        Assert.Equal("Ver\uFFFDification", rung.GetProperty("rung").GetString());
        Assert.Equal("sum\uFFFDmary", rung.GetProperty("summary").GetString());
        Assert.Equal("det\uFFFDails", rung.GetProperty("details").GetString());
        Assert.Equal("fi\uFFFDred", rung.GetProperty("fired")[0].GetString());
    }

    [Fact]
    public void Verdict_replaces_a_NUL_character_in_every_string()
    {
        var verdict = ReviewVerdict.Create(
            ReviewApproval.RequestChanges, ["rea\0son"], MergeRecommendation.NeedsOwner,
            [new ReviewFinding("te\0xt", "src/\0A.cs")]);

        var text = RunEvidenceCodec.Serialize(verdict);

        Assert.DoesNotContain("\\u0000", text);
        using var json = JsonDocument.Parse(text);
        Assert.Equal("rea\uFFFDson", json.RootElement.GetProperty("reasons")[0].GetString());
        var finding = json.RootElement.GetProperty("findings")[0];
        Assert.Equal("te\uFFFDxt", finding.GetProperty("text").GetString());
        Assert.Equal("src/\uFFFDA.cs", finding.GetProperty("path").GetString());
    }

    [Fact]
    public void Nul_in_evidence_is_replaced_on_write()
    {
        var report = new VerificationReport(
            VerifierRun, [RungResult.Failed(rung: "Ch\0ecks", text: "fai\0led", fired: ["fi\0red"])]);
        var verdict = ReviewVerdict.Create(
            ReviewApproval.RequestChanges,
            ["rea\0son"],
            MergeRecommendation.NeedsOwner,
            [new ReviewFinding(Text: "te\0xt", Path: "src/\0A.cs")]);

        var rung = Assert.Single(RunEvidenceCodec.ReadVerification(Run, RunEvidenceCodec.Serialize(report)).Rungs);
        var read = RunEvidenceCodec.ReadVerdict(Run, RunEvidenceCodec.Serialize(verdict));

        Assert.Equal("Ch\uFFFDecks", rung.Rung);
        Assert.Equal("fai\uFFFDled", rung.Summary);
        Assert.Equal("fai\uFFFDled", rung.Details);
        Assert.Equal(["fi\uFFFDred"], rung.Fired);
        Assert.Equal("rea\uFFFDson", Assert.Single(read.Reasons));
        Assert.Equal(new ReviewFinding(Text: "te\uFFFDxt", Path: "src/\uFFFDA.cs"), Assert.Single(read.Findings));
    }

    [Fact]
    public void Verification_report_round_trips()
    {
        var report = new VerificationReport(
            VerifierRun,
            [
                new RungResult("Checks", RungStatus.Failed, "failed: tests (exit 1)", "### tests\nboom", []),
                new RungResult("Architecture", RungStatus.Skipped, "not configured for this project", null, []),
                new RungResult("Integrity", RungStatus.Recorded, "recorded", null, ["skip (a.cs)"]),
            ]);

        var read = RunEvidenceCodec.ReadVerification(Run, RunEvidenceCodec.Serialize(report));

        Assert.Equal(VerifierRun, read.VerifierRun);
        Assert.Equal(report.Rungs.Count, read.Rungs.Count);
        for (var i = 0; i < report.Rungs.Count; i++)
        {
            Assert.Equal(report.Rungs[i].Rung, read.Rungs[i].Rung);
            Assert.Equal(report.Rungs[i].Status, read.Rungs[i].Status);
            Assert.Equal(report.Rungs[i].Summary, read.Rungs[i].Summary);
            Assert.Equal(report.Rungs[i].Details, read.Rungs[i].Details);
            Assert.Equal(report.Rungs[i].Fired, read.Rungs[i].Fired);
        }

        Assert.False(read.Passed);
    }

    [Fact]
    public void Retired_checks_rung_name_reads_as_checks()
    {
        var json = """{"verifierRun":null,"passed":false,"rungs":[{"rung":"Verification","status":"failed","summary":"failed: tests (exit 1)","details":null,"fired":[]}]}""";

        var read = RunEvidenceCodec.ReadVerification(Run, json);

        Assert.Equal(ChecksRung.RungName, Assert.Single(read.Rungs).Rung);
    }

    [Fact]
    public void Tampered_verdict_is_refused()
    {
        const string json = """{"decision":"request_changes","reasons":[],"recommendation":"needs_owner","findings":[]}""";

        var error = Assert.Throws<StoredDataException>(() => RunEvidenceCodec.ReadVerdict(Run, json));

        Assert.Equal("runs", error.Table);
        Assert.Equal(Run, error.Key);
    }

    [Fact]
    public void Verdict_without_findings_reads_with_none()
    {
        var read = RunEvidenceCodec.ReadVerdict(Run, """{"decision":"approve","reasons":[],"recommendation":"merge_as_is"}""");

        Assert.Equal(ReviewApproval.Approve, read.Approval);
        Assert.Empty(read.Findings);
    }

    [Theory]
    [InlineData("""{"decision":"maybe","reasons":[],"recommendation":"merge_as_is","findings":[]}""")]
    [InlineData("not json")]
    public void Malformed_verdict_is_refused(string json)
    {
        var error = Assert.Throws<StoredDataException>(() => RunEvidenceCodec.ReadVerdict(Run, json));

        Assert.Equal("runs", error.Table);
        Assert.Equal(Run, error.Key);
    }
}
