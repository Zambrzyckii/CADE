using System.Text.Json;
using Cade.Adapters.Postgres;
using Cade.Application.Verification;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Postgres;

public sealed class RunResultCodecTests
{
    private static readonly RunId VerifierRun = RunId.ForVerifier(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero), 1);

    [Fact]
    public void Verdict_values_use_the_decision_spellings()
    {
        var verdict = ReviewVerdict.Create(
            ReviewDecision.RequestChanges,
            ["Add the missing test for the empty list"],
            MergeRecommendation.NeedsOwner,
            [new ReviewFinding("The log line repeats the path", "src/A.cs"), new ReviewFinding("No path here", null)]);

        using var json = JsonDocument.Parse(RunResultCodec.Serialize(verdict));

        var root = json.RootElement;
        Assert.Equal("request_changes", root.GetProperty("decision").GetString());
        Assert.Equal("needs_owner", root.GetProperty("recommendation").GetString());
        Assert.Equal(["Add the missing test for the empty list"], root.GetProperty("reasons").EnumerateArray().Select(reason => reason.GetString()));
        var findings = root.GetProperty("findings");
        Assert.Equal("src/A.cs", findings[0].GetProperty("path").GetString());
        Assert.Equal(JsonValueKind.Null, findings[1].GetProperty("path").ValueKind);

        var approved = ReviewVerdict.Create(ReviewDecision.Approve, [], MergeRecommendation.MergeAsIs, []);
        using var approvedJson = JsonDocument.Parse(RunResultCodec.Serialize(approved));
        Assert.Equal("approve", approvedJson.RootElement.GetProperty("decision").GetString());
        Assert.Equal("merge_as_is", approvedJson.RootElement.GetProperty("recommendation").GetString());
    }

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

        using var json = JsonDocument.Parse(RunResultCodec.Serialize(report));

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
    public void Report_without_a_verifier_run_writes_null()
    {
        using var json = JsonDocument.Parse(RunResultCodec.Serialize(new VerificationReport(null, [])));

        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("verifierRun").ValueKind);
        Assert.True(json.RootElement.GetProperty("passed").GetBoolean());
    }
}
