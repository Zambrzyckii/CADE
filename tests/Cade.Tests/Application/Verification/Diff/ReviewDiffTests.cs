using System.Text;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Diff;

namespace Cade.Tests.Application.Verification.Diff;

public sealed class ReviewDiffTests
{
    private static FileChange Change(string path, string patch) =>
        new(Path: path, Kind: ChangeKind.Modified, Rename: null, IsBinary: false, AddedLines: [], RemovedLines: [], Patch: patch);

    private static PathGlob[] Globs(params string[] patterns) => patterns.Select(PathGlob.Parse).ToArray();

    private static readonly ReviewDiffRules ClaushhRules = new(
        Globs("src/Data/Migrations/**"),
        Globs("src/Data/Migrations/*.Designer.cs", "src/Data/Migrations/*ModelSnapshot.cs"),
        Globs("web/package-lock.json"));

    private static readonly PathGlob[] ClaushhIgnored = Globs("web/package-lock.json", "src/Data/Migrations/**");

    private static Dictionary<string, PackageLockSummary> Locks(string path, PackageLockSummary summary) =>
        new Dictionary<string, PackageLockSummary> { [path] = summary };

    private static PackageLockChange Added(string name, string version) => new(name, PackageLockChangeKind.Added, null, version);

    [Fact]
    public void Diff_holds_every_patch_in_path_order()
    {
        var changes = new ChangeSet([Change("a.txt", "diff a\n+one\n"), Change("b.txt", "diff b\n+two\n")]);

        var diff = ReviewDiff.Prepare(changes, []).Text;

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

        var diff = ReviewDiff.Prepare(changes, Globs("web/package-lock.json", "**/*.lock")).Text;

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
                Path: "src/Data/Migrations/Moved.cs", Kind: ChangeKind.Renamed, Rename: new Rename("src/Orders/Moved.cs"),
                IsBinary: false, AddedLines: [], RemovedLines: [], Patch: "diff moved\n+code\n"),
            new FileChange(
                Path: "src/Data/Migrations/New.cs", Kind: ChangeKind.Renamed, Rename: new Rename("src/Data/Migrations/Old.cs"),
                IsBinary: false, AddedLines: [], RemovedLines: [], Patch: "diff regenerated\n+gen\n"),
        ]);

        var diff = ReviewDiff.Prepare(changes, Globs("src/Data/Migrations/**")).Text;

        Assert.Equal(
            "Left out of this diff, generated or lock files: src/Data/Migrations/New.cs\ndiff moved\n+code",
            diff);
    }

    [Fact]
    public void Diff_without_left_out_files_has_no_first_line()
    {
        var diff = ReviewDiff.Prepare(new ChangeSet([Change("a.txt", "diff a\n")]), Globs("**/*.lock")).Text;

        Assert.DoesNotContain("Left out", diff);
    }

    [Fact]
    public void Long_diff_is_cut_at_the_byte_limit()
    {
        var patch = string.Concat(Enumerable.Repeat("+zażółć gęślą jaźń\n", 300_000 / 28));
        var changes = new ChangeSet([Change("a.txt", patch)]);

        var diff = ReviewDiff.Prepare(changes, []).Text;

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
        var diff = ReviewDiff.Prepare(new ChangeSet([Change("a.txt", "diff a\n+one\n")]), []).Text;

        Assert.DoesNotContain("truncated", diff);
    }

    [Fact]
    public void Migration_is_shown_in_full_and_its_generated_companions_are_left_out()
    {
        var changes = new ChangeSet(
        [
            Change("src/Data/Migrations/20261201_AddOrders.cs", "diff migration\n+up\n"),
            Change("src/Data/Migrations/20261201_AddOrders.Designer.cs", "diff designer\n+generated\n"),
            Change("src/Data/Migrations/ClaushhDbContextModelSnapshot.cs", "diff snapshot\n+generated\n"),
            Change("src/Orders.cs", "diff orders\n+code\n"),
        ]);

        var diff = ReviewDiff.Prepare(changes, ClaushhIgnored, ClaushhRules, new Dictionary<string, PackageLockSummary>()).Text;

        Assert.Equal(
            "Left out of this diff, generated or lock files: "
            + "src/Data/Migrations/20261201_AddOrders.Designer.cs, src/Data/Migrations/ClaushhDbContextModelSnapshot.cs\n"
            + "diff migration\n+up\ndiff orders\n+code",
            diff);
    }

    [Fact]
    public void Files_shown_in_full_that_are_not_ignored_are_shown_as_usual()
    {
        var changes = new ChangeSet([Change("db/Seed.cs", "diff seed\n+row\n"), Change("db/Big.cs", "diff big\n+row\n")]);
        var rules = new ReviewDiffRules(Globs("db/**"), [], []);

        var diff = ReviewDiff.Prepare(changes, Globs("db/Big.cs"), rules, new Dictionary<string, PackageLockSummary>()).Text;

        Assert.Equal("diff big\n+row\ndiff seed\n+row", diff);
    }

    [Fact]
    public void Renamed_generated_file_is_left_out_only_when_both_paths_are_not_shown()
    {
        var changes = new ChangeSet(
        [
            new FileChange(
                Path: "src/Data/Migrations/B.Designer.cs", Kind: ChangeKind.Renamed,
                Rename: new Rename("src/Data/Migrations/A.Designer.cs"), IsBinary: false, AddedLines: [], RemovedLines: [],
                Patch: "diff both\n+gen\n"),
            new FileChange(
                Path: "src/Data/Migrations/C.cs", Kind: ChangeKind.Renamed,
                Rename: new Rename("src/Data/Migrations/C.Designer.cs"), IsBinary: false, AddedLines: [], RemovedLines: [],
                Patch: "diff handwritten\n+code\n"),
        ]);

        var diff = ReviewDiff.Prepare(changes, ClaushhIgnored, ClaushhRules, new Dictionary<string, PackageLockSummary>()).Text;

        Assert.Equal(
            "Left out of this diff, generated or lock files: src/Data/Migrations/B.Designer.cs\ndiff handwritten\n+code", diff);
    }

    [Fact]
    public void Lock_block_comes_first_with_source_changes_before_the_rest_and_is_not_named_as_left_out()
    {
        var changes = new ChangeSet(
        [
            Change("web/package-lock.json", "diff lock\n+locked\n"),
            Change("src/a.cs", "diff a\n+code\n"),
            Change("web/z.ts", "diff z\n+code\n"),
        ]);
        PackageLockChange[] lockChanges =
        [
            new("zed", PackageLockChangeKind.VersionChanged, "1.0.0", "1.1.0"),
            new("beta", PackageLockChangeKind.SourceChanged, "2.0.0", "2.0.0"),
            Added("alpha", "3.0.0"),
            new("gamma", PackageLockChangeKind.Removed, "4.0.0", null),
        ];

        var diff = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ClaushhRules,
            Locks("web/package-lock.json", new PackageLockSummary.Compared(lockChanges))).Text;

        Assert.Equal(
            "Package lock web/package-lock.json:\n"
            + "changed source of beta 2.0.0\n"
            + "added alpha 3.0.0\n"
            + "removed gamma 4.0.0\n"
            + "changed zed 1.0.0 to 1.1.0\n"
            + "diff a\n+code\n"
            + "diff z\n+code",
            diff);
    }

    [Fact]
    public void Source_changes_are_listed_first_and_never_fall_behind_the_cap()
    {
        var changes = new ChangeSet([Change("web/package-lock.json", "diff lock\n")]);
        var lockChanges = Enumerable.Range(1, 300)
            .Select(number => new PackageLockChange($"p{number:D3}", PackageLockChangeKind.VersionChanged, "1.0.0", "1.0.1"))
            .Append(new PackageLockChange("zzz", PackageLockChangeKind.SourceChanged, "2.0.0", "2.0.0"))
            .Append(new PackageLockChange("zzy", PackageLockChangeKind.SourceChanged, "2.0.0", "2.0.0"))
            .ToArray();

        var diff = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ClaushhRules,
            Locks("web/package-lock.json", new PackageLockSummary.Compared(lockChanges))).Text;

        var lines = diff.Split('\n');
        Assert.Equal("Package lock web/package-lock.json:", lines[0]);
        Assert.Equal("changed source of zzy 2.0.0", lines[1]);
        Assert.Equal("changed source of zzz 2.0.0", lines[2]);
        Assert.Equal("changed p001 1.0.0 to 1.0.1", lines[3]);
        Assert.Equal("changed p200 1.0.0 to 1.0.1", lines[202]);
        Assert.Equal("and 100 more", lines[203]);
        Assert.Equal(204, lines.Length);
    }

    [Fact]
    public void Lock_block_comes_before_a_large_migration_and_survives_the_cut()
    {
        var migration = string.Concat(Enumerable.Repeat("+migration line of some length\n", 4000));
        var changes = new ChangeSet(
        [
            Change("src/Data/Migrations/Big.cs", "diff migration\n" + migration),
            Change("web/package-lock.json", "diff lock\n"),
        ]);

        var diff = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ClaushhRules,
            Locks("web/package-lock.json", new PackageLockSummary.Compared([Added("fresh", "1.0.0")]))).Text;

        Assert.StartsWith(
            "Package lock web/package-lock.json:\nadded fresh 1.0.0\ndiff migration\n", diff, StringComparison.Ordinal);
        Assert.EndsWith("\n[diff truncated]", diff, StringComparison.Ordinal);
    }

    [Fact]
    public void Unversioned_package_is_named_so()
    {
        var changes = new ChangeSet([Change("web/package-lock.json", "diff lock\n")]);
        PackageLockChange[] lockChanges =
        [
            new("linked", PackageLockChangeKind.Added, null, null),
            new("other", PackageLockChangeKind.VersionChanged, null, "1.0.0")
        ];

        var diff = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ClaushhRules,
            Locks("web/package-lock.json", new PackageLockSummary.Compared(lockChanges))).Text;

        Assert.Equal(
            "Package lock web/package-lock.json:\nadded linked unversioned\nchanged other unversioned to 1.0.0", diff);
    }

    [Theory]
    [InlineData(200, "")]
    [InlineData(201, "\nand 1 more")]
    [InlineData(250, "\nand 50 more")]
    public void Package_lock_summary_is_capped_at_200_lines(int count, string tail)
    {
        var changes = new ChangeSet([Change("web/package-lock.json", "diff lock\n")]);
        var lockChanges = Enumerable.Range(1, count).Select(number => Added($"p{number:D3}", "1.0.0")).ToArray();

        var diff = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ClaushhRules,
            Locks("web/package-lock.json", new PackageLockSummary.Compared(lockChanges))).Text;

        var lines = diff.Split('\n');
        Assert.Equal("Package lock web/package-lock.json:", lines[0]);
        Assert.Equal("added p001 1.0.0", lines[1]);
        Assert.Equal("added p200 1.0.0", lines[200]);
        Assert.Equal(201 + (tail.Length == 0 ? 0 : 1), lines.Length);
        Assert.EndsWith(tail, diff, StringComparison.Ordinal);
    }

    [Fact]
    public void Lock_file_without_package_changes_has_only_its_header()
    {
        var changes = new ChangeSet([Change("web/package-lock.json", "diff lock\n+flag\n")]);

        var diff = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ClaushhRules, Locks("web/package-lock.json", new PackageLockSummary.Compared([]))).Text;

        Assert.Equal("Package lock web/package-lock.json:", diff);
    }

    [Fact]
    public void Unreadable_lock_file_gets_one_line()
    {
        var changes = new ChangeSet([Change("web/package-lock.json", "diff lock\n+x\n")]);

        var diff = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ClaushhRules,
            Locks("web/package-lock.json", new PackageLockSummary.Unreadable("it is not valid JSON"))).Text;

        Assert.Equal("Package lock web/package-lock.json: could not be read, it is not valid JSON", diff);
    }

    [Fact]
    public void Lock_file_without_a_summary_is_reported_as_unreadable()
    {
        var changes = new ChangeSet([Change("web/package-lock.json", "diff lock\n+x\n")]);

        var diff = ReviewDiff.Prepare(changes, ClaushhIgnored, ClaushhRules, new Dictionary<string, PackageLockSummary>()).Text;

        Assert.Equal("Package lock web/package-lock.json: could not be read, no summary was built", diff);
    }

    [Fact]
    public void Package_lock_summary_is_compared_or_unreadable()
    {
        var rules = new ReviewDiffRules([], [], Globs("web/package-lock.json", "web2/package-lock.json"));
        var summaries = new Dictionary<string, PackageLockSummary>
        {
            ["web/package-lock.json"] = new PackageLockSummary.Compared([Added("fresh", "1.0.0")]),
            ["web2/package-lock.json"] = new PackageLockSummary.Unreadable("it is not valid JSON"),
        };
        var changes = new ChangeSet([Change("web/package-lock.json", "diff\n"), Change("web2/package-lock.json", "diff\n")]);

        var diff = ReviewDiff.Prepare(changes, [], rules, summaries).Text;

        Assert.Equal(
            "Package lock web/package-lock.json:\nadded fresh 1.0.0\n"
            + "Package lock web2/package-lock.json: could not be read, it is not valid JSON",
            diff);
    }

    [Fact]
    public void Lock_file_outside_the_ignored_globs_is_still_summarised()
    {
        var changes = new ChangeSet([Change("web/package-lock.json", "diff lock\n+x\n")]);

        var diff = ReviewDiff.Prepare(
            changes, [], ClaushhRules,
            Locks("web/package-lock.json", new PackageLockSummary.Compared([Added("a", "1.0.0")]))).Text;

        Assert.Equal("Package lock web/package-lock.json:\nadded a 1.0.0", diff);
    }

    [Fact]
    public void Ignored_file_shown_in_full_wins_over_the_lock_summary()
    {
        var changes = new ChangeSet([Change("web/package-lock.json", "diff lock\n+x\n")]);
        var rules = new ReviewDiffRules(Globs("web/**"), [], Globs("web/package-lock.json"));

        var diff = ReviewDiff.Prepare(changes, ClaushhIgnored, rules, new Dictionary<string, PackageLockSummary>()).Text;

        Assert.Equal("diff lock\n+x", diff);
    }

    [Fact]
    public void Lock_files_to_summarise_are_the_changed_files_that_the_diff_will_summarise()
    {
        var changes = new ChangeSet(
        [
            Change("web/package-lock.json", "diff lock\n"),
            Change("web/other/package-lock.json", "diff other\n"),
            Change("src/a.cs", "diff a\n"),
        ]);

        var locks = ReviewDiff.PackageLocksOf(changes, ClaushhIgnored, ClaushhRules);

        Assert.Equal(["web/package-lock.json"], locks.Select(file => file.Path));
        Assert.Empty(ReviewDiff.PackageLocksOf(changes, ClaushhIgnored, ReviewDiffRules.None));
    }

    [Fact]
    public void Empty_rules_keep_the_old_output()
    {
        var changes = new ChangeSet(
        [
            Change("src/a.cs", "diff a\n+code\n"),
            Change("web/package-lock.json", "diff lock\n+locked\n"),
            Change("src/Data/Migrations/M.cs", "diff m\n+up\n"),
        ]);

        var diff = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ReviewDiffRules.None, new Dictionary<string, PackageLockSummary>()).Text;

        Assert.Equal(ReviewDiff.Prepare(changes, ClaushhIgnored).Text, diff);
        Assert.Equal(
            "Left out of this diff, generated or lock files: src/Data/Migrations/M.cs, web/package-lock.json\ndiff a\n+code",
            diff);
    }

    [Fact]
    public void Diff_that_fits_is_not_cut()
    {
        var result = ReviewDiff.Prepare(new ChangeSet([Change("a.txt", "diff a\n+one\n")]), []);

        Assert.False(result.Cut);
        Assert.Equal("diff a\n+one", result.Text);
    }

    [Fact]
    public void Diff_of_exactly_the_byte_limit_is_not_cut_and_one_more_line_is()
    {
        var lines = Enumerable.Repeat(new string('x', 99), 599).Append(new string('y', 100)).ToArray();
        var fits = ReviewDiff.Prepare(new ChangeSet([Change("a.txt", string.Join('\n', lines))]), []);
        var over = ReviewDiff.Prepare(new ChangeSet([Change("a.txt", string.Join('\n', lines.Append("z")))]), []);

        Assert.Equal(ReviewDiff.MaxBytes, Encoding.UTF8.GetByteCount(fits.Text));
        Assert.False(fits.Cut);
        Assert.True(over.Cut);
        Assert.EndsWith("\n[diff truncated]", over.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_left_out_line_that_pushes_the_lock_block_past_the_cut_is_reported_as_cut()
    {
        var left = Enumerable.Range(0, 1000)
            .Select(number => Change($"src/Data/Migrations/{number:D4}_{new string('n', 60)}.Designer.cs", "diff d\n")).ToArray();
        var changes = new ChangeSet([.. left, Change("web/package-lock.json", "diff lock\n")]);

        var result = ReviewDiff.Prepare(
            changes, ClaushhIgnored, ClaushhRules,
            Locks(
                "web/package-lock.json",
                new PackageLockSummary.Compared([new("a", PackageLockChangeKind.SourceChanged, "1.0.0", "1.0.0")])));

        Assert.True(result.Cut);
    }

    [Fact]
    public void Second_lock_file_behind_a_long_first_block_is_reported_as_cut()
    {
        var rules = new ReviewDiffRules([], [], Globs("web/package-lock.json", "web2/package-lock.json"));
        var many = Enumerable.Range(1, 3000)
            .Select(number => new PackageLockChange(
                $"source-changed-package-with-a-long-name-{number:D5}", PackageLockChangeKind.SourceChanged, "1.0.0", "1.0.0"))
            .ToArray();
        var summaries = new Dictionary<string, PackageLockSummary>
        {
            ["web/package-lock.json"] = new PackageLockSummary.Compared(many),
            ["web2/package-lock.json"] =
                new PackageLockSummary.Compared([new("late", PackageLockChangeKind.SourceChanged, "1.0.0", "1.0.0")]),
        };
        var changes = new ChangeSet([Change("web/package-lock.json", "diff\n"), Change("web2/package-lock.json", "diff\n")]);

        var result = ReviewDiff.Prepare(changes, [], rules, summaries);

        Assert.True(result.Cut);
        Assert.DoesNotContain("changed source of late", result.Text, StringComparison.Ordinal);
    }
}
