using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using static Cade.Tests.Support.Verification.LadderSamples;

namespace Cade.Tests.Application.Verification.Ladder.Rungs;

public sealed class IntegrityRungTests
{
    private static readonly VerificationRules Project = SampleRun.Verification() with
    {
        Integrity = new IntegrityRules(
            ["[Fact", "[Theory"], ["Skip =", "[Ignore]"], ["Assert."],
            [PathGlob.Parse("jest.config.js"), PathGlob.Parse("web/.npmrc"), PathGlob.Parse("old-config/**")])
    };

    private readonly IntegrityRung _rung = new();

    private RungResult Evaluate(params FileChange[] changes) => _rung.Evaluate(Evidence(Project, changes));

    [Fact]
    public void New_tests_fire_nothing()
    {
        var result = Evaluate(Change(
            "tests/NewTests.cs", ChangeKind.Added, added: ["[Fact]", "Assert.Equal(1, 1);", "Assert.True(true);"]));

        Assert.Equal("Integrity", _rung.Name);
        Assert.Equal(new RungResult("Integrity", RungStatus.Passed, "no rule fired", null, []), result);
    }

    [Fact]
    public void Deleted_test_file_fires()
    {
        var result = Evaluate(Change("tests/OldTests.cs", ChangeKind.Deleted), Change("tests/Other.cs", ChangeKind.Deleted));

        Assert.Equal(RungStatus.Recorded, result.Status);
        Assert.Equal(["deleted-test-file (tests/OldTests.cs, tests/Other.cs)"], result.Fired);
    }

    [Fact]
    public void Test_renamed_out_of_the_test_files_fires_as_deleted()
    {
        var result = Evaluate(
            Change("src/Moved.cs", ChangeKind.Renamed, oldPath: "tests/Moved.cs"),
            Change("tests/Within.cs", ChangeKind.Renamed, oldPath: "tests/Before.cs"));

        Assert.Equal(["deleted-test-file (tests/Moved.cs)"], result.Fired);
    }

    [Fact]
    public void Removed_test_case_fires()
    {
        var result = Evaluate(Change("tests/ATests.cs", removed: ["[Fact]", "[Theory]", "[Fact]"], added: ["[Fact]"]));

        Assert.Equal(["removed-test-case (3 removed, 1 added)"], result.Fired);
    }

    [Fact]
    public void Added_skip_marker_fires()
    {
        var result = Evaluate(
            Change("tests/ATests.cs", added: ["[Fact(Skip = \"later\")]"]),
            Change("tests/BTests.cs", added: ["[Fact]"]),
            Change("src/Prod.cs", added: ["[Ignore]"]));

        Assert.Equal(["added-skip-marker (tests/ATests.cs)"], result.Fired);
    }

    [Fact]
    public void Fewer_assertions_fire()
    {
        var result = Evaluate(
            Change("tests/ATests.cs", removed: ["Assert.Equal(1, x);", "Assert.True(y);"], added: ["Assert.True(y);"]));

        Assert.Equal(["fewer-assertions (2 removed, 1 added)"], result.Fired);
    }

    [Fact]
    public void Changed_test_config_fires()
    {
        var result = Evaluate(
            Change("jest.config.js", added: ["x"]),
            Change("web/.npmrc", ChangeKind.Renamed, oldPath: "web/old.npmrc"),
            Change("src/Moved.js", ChangeKind.Renamed, oldPath: "old-config/a.js"));

        Assert.Equal(["changed-test-config (jest.config.js, web/.npmrc, old-config/a.js)"], result.Fired);
    }

    [Fact]
    public void Edited_test_with_the_same_assertions_fires_nothing()
    {
        var result = Evaluate(Change(
            "tests/ATests.cs",
            removed: ["[Fact]", "Assert.Equal(1, x);"],
            added: ["[Fact]", "Assert.Equal(1, Compute(x));"]));

        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Empty(result.Fired);
    }

    [Fact]
    public void Production_file_lines_are_not_counted()
    {
        var result = Evaluate(Change("src/Checks.cs", removed: ["Assert.NotNull(x);", "[Fact]"], added: []));

        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Empty(result.Fired);
    }

    [Fact]
    public void Integrity_never_fails()
    {
        var result = Evaluate(
            Change("tests/Gone.cs", ChangeKind.Deleted),
            Change(
                "tests/ATests.cs",
                removed: ["[Fact]", "[Fact]", "Assert.True(x);", "Assert.True(y);"],
                added: ["[Fact(Skip = \"x\")]"]),
            Change("jest.config.js", added: ["x"]));

        Assert.Equal(RungStatus.Recorded, result.Status);
        Assert.Null(result.Details);
        Assert.Equal(
            [
                "deleted-test-file (tests/Gone.cs)",
                "removed-test-case (2 removed, 1 added)",
                "added-skip-marker (tests/ATests.cs)",
                "fewer-assertions (2 removed, 0 added)",
                "changed-test-config (jest.config.js)",
            ],
            result.Fired);
        Assert.Equal("rules fired: " + string.Join(", ", result.Fired), result.Summary);
    }

    [Fact]
    public void Continuation_judges_only_what_the_agent_changed()
    {
        var owner = Change("tests/OldTests.cs", ChangeKind.Deleted);
        var agent = Change("src/Orders.cs", added: ["x"]);

        var result = _rung.Evaluate(Evidence(Project, [owner, agent], ownChanges: [agent]));

        Assert.Equal(new RungResult("Integrity", RungStatus.Passed, "no rule fired", null, []), result);
    }

    [Fact]
    public void Continuation_still_fires_for_what_the_agent_deleted()
    {
        var owner = Change("src/Orders.cs", added: ["x"]);
        var agent = Change("tests/OldTests.cs", ChangeKind.Deleted);

        var result = _rung.Evaluate(Evidence(Project, [owner, agent], ownChanges: [agent]));

        Assert.Equal(["deleted-test-file (tests/OldTests.cs)"], result.Fired);
    }
}
