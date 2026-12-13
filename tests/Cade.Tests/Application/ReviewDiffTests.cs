using System.Text;
using Cade.Application.Verification;

namespace Cade.Tests.Application;

public sealed class ReviewDiffTests
{
    private static FileChange Change(string path, string patch) =>
        new(path, null, ChangeKind.Modified, false, [], [], patch);

    private static PathGlob[] Globs(params string[] patterns) => patterns.Select(PathGlob.Parse).ToArray();

    [Fact]
    public void Diff_holds_every_patch_in_path_order()
    {
        var changes = new ChangeSet([Change("a.txt", "diff a\n+one\n"), Change("b.txt", "diff b\n+two\n")]);

        var diff = ReviewDiff.Build(changes, []);

        Assert.Equal("diff a\n+one\ndiff b\n+two", diff);
    }

    [Fact]
    public void Left_out_files_are_named_but_not_shown()
    {
        var changes = new ChangeSet(
        [
            Change("src/a.cs", "diff a\n+code\n"),
            Change("web/package-lock.json", "diff lock\n+locked\n"),
            Change("web/yarn.lock", "diff yarn\n+yarned\n"),
        ]);

        var diff = ReviewDiff.Build(changes, Globs("web/package-lock.json", "**/*.lock"));

        Assert.Equal(
            "Left out of this diff, generated or lock files: web/package-lock.json, web/yarn.lock\ndiff a\n+code",
            diff);
    }

    [Fact]
    public void Renamed_file_is_left_out_only_when_both_paths_match()
    {
        var changes = new ChangeSet(
        [
            new FileChange(
                "src/Data/Migrations/Moved.cs", "src/Orders/Moved.cs", ChangeKind.Renamed, false, [], [], "diff moved\n+code\n"),
            new FileChange(
                "src/Data/Migrations/New.cs", "src/Data/Migrations/Old.cs", ChangeKind.Renamed, false, [], [], "diff regenerated\n+gen\n"),
        ]);

        var diff = ReviewDiff.Build(changes, Globs("src/Data/Migrations/**"));

        Assert.Equal(
            "Left out of this diff, generated or lock files: src/Data/Migrations/New.cs\ndiff moved\n+code",
            diff);
    }

    [Fact]
    public void Diff_without_left_out_files_has_no_first_line()
    {
        var diff = ReviewDiff.Build(new ChangeSet([Change("a.txt", "diff a\n")]), Globs("**/*.lock"));

        Assert.DoesNotContain("Left out", diff);
    }

    [Fact]
    public void Long_diff_is_cut_at_the_byte_limit()
    {
        var patch = string.Concat(Enumerable.Repeat("+zażółć gęślą jaźń\n", 300_000 / 28));
        var changes = new ChangeSet([Change("a.txt", patch)]);

        var diff = ReviewDiff.Build(changes, []);

        const string marker = "[diff truncated]";
        Assert.EndsWith("\n" + marker, diff);
        var kept = diff[..^(marker.Length + 1)];
        Assert.True(Encoding.UTF8.GetByteCount(kept) <= ReviewDiff.MaxBytes);
        Assert.True(Encoding.UTF8.GetByteCount(kept) > ReviewDiff.MaxBytes - 40);
        Assert.All(kept.Split('\n'), line => Assert.Equal("+zażółć gęślą jaźń", line));
    }

    [Fact]
    public void Diff_that_fits_has_no_marker()
    {
        var diff = ReviewDiff.Build(new ChangeSet([Change("a.txt", "diff a\n+one\n")]), []);

        Assert.DoesNotContain("truncated", diff);
    }
}
