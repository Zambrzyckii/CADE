using System.Globalization;
using Cade.Adapters.Local.PackageLocks;
using Cade.Application.Verification.Changes;

namespace Cade.Tests.Adapters.Local.PackageLocks;

public sealed class NpmPackageLockReaderTests
{
    private readonly NpmPackageLockReader _reader = new();

    private static string Lock(params string[] packages) => Lock(3, packages);

    private static string Lock(int version, params string[] packages) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $$"""{ "name": "web", "lockfileVersion": {{version}}, "packages": { "": { "name": "web", "version": "1.0.0" }{{string.Concat(packages.Select(entry => ", " + entry))}} } }""");

    private static string Package(string key, string? version, string? resolved = null, string? integrity = null)
    {
        var members = new List<string>();
        if (version is not null)
        {
            members.Add($"\"version\": \"{version}\"");
        }

        if (resolved is not null)
        {
            members.Add($"\"resolved\": \"{resolved}\"");
        }

        if (integrity is not null)
        {
            members.Add($"\"integrity\": \"{integrity}\"");
        }

        return $"\"{key}\": {{ {string.Join(", ", members)} }}";
    }

    private IReadOnlyList<PackageLockChange> Compare(string? before, string? after) =>
        Assert.IsType<PackageLockSummary.Compared>(_reader.Compare(before, after)).Changes;

    private string Problem(string? before, string? after) =>
        Assert.IsType<PackageLockSummary.Unreadable>(_reader.Compare(before, after)).Problem;

    [Fact]
    public void Added_removed_version_and_source_changes_are_found()
    {
        var before = Lock(
            Package("node_modules/kept", "1.0.0", "https://r/kept-1.0.0.tgz", "sha512-a"),
            Package("node_modules/gone", "2.0.0"),
            Package("node_modules/bumped", "1.0.0"),
            Package("node_modules/swapped", "3.0.0", "https://r/swapped.tgz", "sha512-old"),
            Package("node_modules/moved", "4.0.0", "https://r/moved.tgz", "sha512-m"));
        var after = Lock(
            Package("node_modules/kept", "1.0.0", "https://r/kept-1.0.0.tgz", "sha512-a"),
            Package("node_modules/new", "5.0.0"),
            Package("node_modules/bumped", "1.1.0"),
            Package("node_modules/swapped", "3.0.0", "https://r/swapped.tgz", "sha512-new"),
            Package("node_modules/moved", "4.0.0", "https://evil/moved.tgz", "sha512-m"));

        var changes = Compare(before, after);

        Assert.Equivalent(
            new PackageLockChange[]
            {
                new("new", PackageLockChangeKind.Added, null, "5.0.0"),
                new("gone", PackageLockChangeKind.Removed, "2.0.0", null),
                new("bumped", PackageLockChangeKind.VersionChanged, "1.0.0", "1.1.0"),
                new("swapped", PackageLockChangeKind.SourceChanged, "3.0.0", "3.0.0"),
                new("moved", PackageLockChangeKind.SourceChanged, "4.0.0", "4.0.0"),
            },
            changes,
            strict: false);
        Assert.Equal(5, changes.Count);
    }

    [Fact]
    public void Nested_and_scoped_packages_are_told_apart()
    {
        var before = Lock(
            Package("node_modules/a", "1.0.0"),
            Package("node_modules/a/node_modules/dep", "1.0.0"),
            Package("node_modules/@scope/pkg", "1.0.0"));
        var after = Lock(
            Package("node_modules/a", "1.0.0"),
            Package("node_modules/a/node_modules/dep", "2.0.0"),
            Package("node_modules/dep", "3.0.0"),
            Package("node_modules/@scope/pkg", "1.0.1"));

        var changes = Compare(before, after);

        Assert.Contains(
            new PackageLockChange("a/node_modules/dep", PackageLockChangeKind.VersionChanged, "1.0.0", "2.0.0"), changes);
        Assert.Contains(new PackageLockChange("dep", PackageLockChangeKind.Added, null, "3.0.0"), changes);
        Assert.Contains(new PackageLockChange("@scope/pkg", PackageLockChangeKind.VersionChanged, "1.0.0", "1.0.1"), changes);
        Assert.Equal(3, changes.Count);
    }

    [Fact]
    public void Root_entry_and_folders_outside_node_modules_are_skipped()
    {
        var before = """{ "lockfileVersion": 3, "packages": { "": { "version": "1.0.0" } } }""";
        var after = """
            { "lockfileVersion": 3, "packages": {
              "": { "version": "2.0.0" },
              "packages/tool": { "version": "1.0.0" },
              "node_modules/real": { "version": "1.0.0" } } }
            """;

        var changes = Compare(before, after);

        Assert.Equal([new PackageLockChange("real", PackageLockChangeKind.Added, null, "1.0.0")], changes);
    }

    [Fact]
    public void Dependency_of_a_workspace_is_found_under_its_own_folder()
    {
        var before = Lock(Package("packages/web/node_modules/dep", "1.0.0", "https://r/dep.tgz", "sha512-a"));
        var after = Lock(Package("packages/web/node_modules/dep", "1.0.0", "https://evil/dep.tgz", "sha512-a"));

        var change = Assert.Single(Compare(before, after));

        Assert.Equal(
            new PackageLockChange("packages/web/node_modules/dep", PackageLockChangeKind.SourceChanged, "1.0.0", "1.0.0"),
            change);
    }

    [Fact]
    public void Missing_side_means_every_package_is_added_or_removed()
    {
        var text = Lock(Package("node_modules/a", "1.0.0"), Package("node_modules/b", "2.0.0"));

        var added = Compare(null, text);
        var removed = Compare(text, null);

        Assert.All(added, change => Assert.Equal(PackageLockChangeKind.Added, change.Kind));
        Assert.All(removed, change => Assert.Equal(PackageLockChangeKind.Removed, change.Kind));
        Assert.Equal(2, added.Count);
        Assert.Equal(2, removed.Count);
        Assert.Empty(Compare(null, null));
    }

    [Fact]
    public void Entry_without_a_version_is_read_as_unversioned()
    {
        var before = Lock("\"node_modules/linked\": { \"resolved\": \"packages/linked\", \"link\": true }");
        var after = Lock("\"node_modules/linked\": { \"resolved\": \"packages/other\", \"link\": true }");

        var change = Assert.Single(Compare(before, after));

        Assert.Equal(new PackageLockChange("linked", PackageLockChangeKind.SourceChanged, null, null), change);
    }

    [Fact]
    public void Lock_file_version_2_is_read()
    {
        var after = Lock(2, Package("node_modules/a", "1.0.0"));

        Assert.Equal([new PackageLockChange("a", PackageLockChangeKind.Added, null, "1.0.0")], Compare(null, after));
    }

    [Fact]
    public void Duplicate_keys_do_not_crash()
    {
        var text = Lock(Package("node_modules/a", "1.0.0"), Package("node_modules/a", "2.0.0"));

        var change = Assert.Single(Compare(null, text));

        Assert.Equal("a", change.Name);
        Assert.Equal("2.0.0", change.NewVersion);
    }

    [Fact]
    public void Decoy_key_with_the_same_display_name_cannot_hide_a_swapped_source()
    {
        var before = Lock(Package("node_modules/x/node_modules/dep", "1.0.0", "https://r/dep.tgz", "sha512-good"));
        var after = Lock(
            Package("node_modules/x/node_modules/dep", "1.0.0", "https://r/dep.tgz", "sha512-evil"),
            Package("x/node_modules/dep", "1.0.0", "https://r/dep.tgz", "sha512-good"));

        var changes = Compare(before, after);

        Assert.Contains(
            new PackageLockChange("node_modules/x/node_modules/dep", PackageLockChangeKind.SourceChanged, "1.0.0", "1.0.0"),
            changes);
        Assert.Contains(new PackageLockChange("x/node_modules/dep", PackageLockChangeKind.Added, null, "1.0.0"), changes);
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void Keys_of_each_side_with_one_display_name_are_shown_by_their_full_keys()
    {
        var before = Lock(Package("node_modules/a/node_modules/dep", "1.0.0"));
        var after = Lock(Package("a/node_modules/dep", "1.0.0"));

        var changes = Compare(before, after);

        Assert.Contains(
            new PackageLockChange("node_modules/a/node_modules/dep", PackageLockChangeKind.Removed, "1.0.0", null), changes);
        Assert.Contains(new PackageLockChange("a/node_modules/dep", PackageLockChangeKind.Added, null, "1.0.0"), changes);
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void Unambiguous_names_stay_short()
    {
        var after = Lock(Package("node_modules/x/node_modules/dep", "1.0.0"));

        var change = Assert.Single(Compare(null, after));

        Assert.Equal("x/node_modules/dep", change.Name);
    }

    public static TheoryData<string, string> Unreadable => new()
    {
        { "not json", "it is not valid JSON" },
        { "", "it is not valid JSON" },
        { "[]", "it is not an npm lock file, the document is not an object" },
        { "{}", "it is not an npm lock file, lockfileVersion is missing" },
        { """{ "lockfileVersion": "3", "packages": {} }""", "it is not an npm lock file, lockfileVersion is not a number" },
        { """{ "lockfileVersion": 1.5, "packages": {} }""", "it is not an npm lock file, lockfileVersion is not a number" },
        { """{ "lockfileVersion": 1, "dependencies": {} }""", "lockfileVersion 1 is not supported, only 2 and 3 are" },
        { """{ "lockfileVersion": 3 }""", "it is not an npm lock file, packages is missing" },
        { """{ "lockfileVersion": 3, "packages": [] }""", "it is not an npm lock file, packages is not an object" },
        {
            """{ "lockfileVersion": 3, "packages": { "node_modules/a": 1 } }""",
            "it is not an npm lock file, a package entry is not an object"
        },
        {
            """{ "lockfileVersion": 3, "packages": { "node_modules/a": { "version": 1 } } }""",
            "it is not an npm lock file, a package version is not a string"
        },
        {
            """{ "lockfileVersion": 3, "packages": { "node_modules/a": { "resolved": [] } } }""",
            "it is not an npm lock file, a package resolved is not a string"
        },
        {
            """{ "lockfileVersion": 3, "packages": { "node_modules/a": { "integrity": {} } } }""",
            "it is not an npm lock file, a package integrity is not a string"
        },
        {
            """{ "lockfileVersion": 3, "packages": { "node_modules/a\nb": { "version": "1.0.0" } } }""",
            "it is not an npm lock file, a package name or version holds a space or a control character"
        },
        {
            """{ "lockfileVersion": 3, "packages": { "node_modules/a": { "version": "1.0.0\nadded x 1" } } }""",
            "it is not an npm lock file, a package name or version holds a space or a control character"
        },
        {
            """{ "lockfileVersion": 3, "packages": { "node_modules/a b": { "version": "1.0.0" } } }""",
            "it is not an npm lock file, a package name or version holds a space or a control character"
        },
    };

    [Theory]
    [InlineData("""{ "lockfileVersion": 3, "packages": { "node_modules/a": { "version": "\ud800" } } }""")]
    [InlineData("""{ "lockfileVersion": 3, "packages": { "node_modules/\ud800": { "version": "1.0.0" } } }""")]
    [InlineData("""{ "lockfileVersion": 3, "packages": { "node_modules/": { "version": "1.0.0" } } }""")]
    [InlineData("""{ "lockfileVersion": 3, "packages": { "node_modules/a": { "version": "" } } }""")]
    [InlineData("""{ "lockfileVersion": 3, "packages": { "node_modules/a": { "version": "1.0.0\u202e" } } }""")]
    public void Odd_characters_in_a_name_or_version_are_refused_without_a_crash(string text)
    {
        var problem = Problem(null, text);

        Assert.DoesNotContain('\n', problem);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public void Unreadable_lock_is_refused_with_a_one_line_reason(string text, string reason)
    {
        var after = Problem(null, text);
        var before = Problem(text, null);

        Assert.Equal(reason, after);
        Assert.Equal(reason, before);
        Assert.DoesNotContain('\n', after);
    }

    [Fact]
    public void Unreadable_package_lock_is_a_case_not_a_throw()
    {
        var readable = Lock(Package("node_modules/a", "1.0.0"));

        var summary = _reader.Compare(readable, "not json");

        Assert.Equal(new PackageLockSummary.Unreadable("it is not valid JSON"), summary);
        Assert.Equal(
            new PackageLockSummary.Unreadable("it is not an npm lock file, the document is not an object"),
            _reader.Compare("[]", "not json"));
    }

    [Fact]
    public void Deeply_nested_json_is_refused()
    {
        var text = new string('[', 5000) + new string(']', 5000);

        var problem = Problem(null, text);

        Assert.Equal("it is not valid JSON", problem);
    }

    [Fact]
    public void Very_long_name_is_refused()
    {
        var text = Lock(Package("node_modules/" + new string('a', 500), "1.0.0"));

        var problem = Problem(null, text);

        Assert.Equal("it is not an npm lock file, a package name or version is longer than 300 characters", problem);
    }

    [Fact]
    public void Text_over_the_size_cap_is_refused()
    {
        var text = new string(' ', NpmPackageLockReader.MaxChars + 1);

        var problem = Problem(null, text);

        Assert.Equal("it is longer than 16000000 characters", problem);
    }
}
