using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Diff;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using static Cade.Tests.Support.Verification.LadderSamples;

namespace Cade.Tests.Application.Verification.Ladder.Rungs;

public sealed class SizeLimitRungTests
{
    private static readonly VerificationRules Project = SampleRun.Verification() with
    {
        SizeLimit = new SizeLimit(
            6, 200, 6, 400, [PathGlob.Parse("web/package-lock.json"), PathGlob.Parse("src/Data/Migrations/**")])
    };

    private readonly SizeLimitRung _rung = new();

    private RungResult Evaluate(IEnumerable<FileChange> changes) => _rung.Evaluate(Evidence(Project, changes));

    private static FileChange Files(
        string path, int added, int removed = 0, ChangeKind kind = ChangeKind.Modified, string? oldPath = null) =>
        Change(
            path, kind, added: [.. Enumerable.Repeat("+", added)], removed: [.. Enumerable.Repeat("-", removed)],
            oldPath: oldPath);

    private static IEnumerable<FileChange> Many(string folder, int count, int lines) =>
        Enumerable.Range(1, count).Select(number => Files($"{folder}/F{number}.cs", lines));

    [Fact]
    public void Migration_shown_to_the_reviewer_in_full_still_does_not_count()
    {
        var project = Project with { Review = new ReviewDiffRules([PathGlob.Parse("src/Data/Migrations/**")], [], []) };

        var result = _rung.Evaluate(Evidence(project, [Files("src/Data/Migrations/M.cs", 900), Files("src/Orders.cs", 10)]));

        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Equal("1 production files and 10 lines, 0 test files and 0 lines", result.Summary);
    }

    [Fact]
    public void Change_within_the_limits_passes()
    {
        var result = Evaluate([.. Many("src", 5, 20), Files("src/Edited.cs", 50, 50), .. Many("tests", 3, 100)]);

        Assert.Equal("Size limit", _rung.Name);
        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Equal("6 production files and 200 lines, 3 test files and 300 lines", result.Summary);
        Assert.Null(result.Details);
    }

    [Fact]
    public void Too_many_production_files_fail()
    {
        var result = Evaluate(Many("src", 7, 1));

        Assert.Equal(RungStatus.Failed, result.Status);
        Assert.Equal("over the limit: 7 production files (limit 6)", result.Summary);
        Assert.Equal(
            "The change is over the size limit of this project, 7 production files (limit 6). "
            + "Make a smaller change that still meets the task. "
            + "If the task cannot be met within the limit, keep the change small and say so in the handoff.",
            result.Details);
    }

    [Fact]
    public void Too_many_production_lines_fail()
    {
        var result = Evaluate([Files("src/Big.cs", 150, 51), .. Many("tests", 7, 100)]);

        Assert.Equal(
            "over the limit: 201 production lines (limit 200), 7 test files (limit 6), 700 test lines (limit 400)",
            result.Summary);
        Assert.Contains("size limit of this project, 201 production lines (limit 200), 7 test files", result.Details);
    }

    [Fact]
    public void Test_files_have_their_own_limit()
    {
        var result = Evaluate([.. Many("src", 5, 10), .. Many("tests", 6, 60)]);

        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Equal("5 production files and 50 lines, 6 test files and 360 lines", result.Summary);
    }

    [Fact]
    public void Ignored_files_are_not_counted()
    {
        var result = Evaluate(
        [
            Files("web/package-lock.json", 3000, 2000),
            Files("src/Data/Migrations/20261212_Init.cs", 500, kind: ChangeKind.Added),
            Files("src/Real.cs", 10),
        ]);

        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Equal("1 production files and 10 lines, 0 test files and 0 lines", result.Summary);
    }

    [Fact]
    public void Production_file_renamed_into_an_ignored_folder_is_still_counted()
    {
        var result = Evaluate(
        [
            Files("src/Data/Migrations/Moved.cs", 100, 100, ChangeKind.Renamed, "src/Orders/Moved.cs"),
            Files("src/Data/Migrations/Regenerated.cs", 20, 10, ChangeKind.Renamed, "src/Data/Migrations/Old.cs"),
        ]);

        Assert.Equal("1 production files and 200 lines, 0 test files and 0 lines", result.Summary);
    }

    [Fact]
    public void Binary_file_counts_as_a_file()
    {
        var result = Evaluate([.. Many("src", 6, 1), Change("src/logo.png", ChangeKind.Added, binary: true)]);

        Assert.Equal(RungStatus.Failed, result.Status);
        Assert.Equal("over the limit: 7 production files (limit 6)", result.Summary);
    }

    [Fact]
    public void Summary_has_no_pipe_or_line_break()
    {
        var passed = Evaluate(Many("src", 2, 3));
        var failed = Evaluate([.. Many("src", 9, 100), .. Many("tests", 9, 100)]);

        Assert.All([passed.Summary, failed.Summary], summary =>
        {
            Assert.DoesNotContain('|', summary);
            Assert.DoesNotContain('\n', summary);
            Assert.DoesNotContain('\r', summary);
        });
    }

    [Fact]
    public void Continuation_counts_only_what_the_agent_changed()
    {
        var owner = Many("src", 10, 20).ToArray();
        var agent = Files("src/Agent.cs", 5);

        var result = _rung.Evaluate(Evidence(Project, [.. owner, agent], ownChanges: [agent]));

        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Equal("1 production files and 5 lines, 0 test files and 0 lines", result.Summary);
    }

    [Fact]
    public void Continuation_fails_when_the_agent_alone_is_over_the_limit()
    {
        var agent = Many("src", 7, 10).ToArray();

        var result = _rung.Evaluate(Evidence(Project, [Files("src/Owner.cs", 1), .. agent], ownChanges: agent));

        Assert.Equal(RungStatus.Failed, result.Status);
    }
}
