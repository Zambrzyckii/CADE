using System.Globalization;
using System.Text.Json;
using Cade.Application.Ports;
using Cade.Application.Verification.Changes;

namespace Cade.Adapters.Local.PackageLocks;

internal sealed class NpmPackageLockReader : IPackageLockReader
{
    internal const int MaxChars = 16_000_000;

    private const int MaxDepth = 64;
    private const int MaxNameChars = 300;
    private const string PackagePrefix = "node_modules/";
    private const string NestedPrefix = "/node_modules/";

    public PackageLockSummary Compare(string? before, string? after)
    {
        var was = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var now = new Dictionary<string, Entry>(StringComparer.Ordinal);
        if ((Read(before, was) ?? Read(after, now)) is { } problem)
        {
            return new PackageLockSummary.Unreadable(problem);
        }

        var names = DisplayNames(was, now);

        var changes = new List<PackageLockChange>();
        foreach (var (key, entry) in now)
        {
            if (!was.TryGetValue(key, out var old))
            {
                changes.Add(new PackageLockChange(
                    Name: names[key],
                    Kind: PackageLockChangeKind.Added,
                    OldVersion: null,
                    NewVersion: entry.Version));
            }
            else if (old.Version != entry.Version)
            {
                changes.Add(new PackageLockChange(
                    Name: names[key],
                    Kind: PackageLockChangeKind.VersionChanged,
                    OldVersion: old.Version,
                    NewVersion: entry.Version));
            }
            else if (old.Resolved != entry.Resolved || old.Integrity != entry.Integrity)
            {
                changes.Add(new PackageLockChange(
                    Name: names[key],
                    Kind: PackageLockChangeKind.SourceChanged,
                    OldVersion: old.Version,
                    NewVersion: entry.Version));
            }
        }

        changes.AddRange(was
            .Where(pair => !now.ContainsKey(pair.Key))
            .Select(pair => new PackageLockChange(
                Name: names[pair.Key],
                Kind: PackageLockChangeKind.Removed,
                OldVersion: pair.Value.Version,
                NewVersion: null)));
        return new PackageLockSummary.Compared(changes);
    }

    /// <summary>Returns null after it filled entries, or the one line problem of a text that is no readable lock file.</summary>
    private static string? Read(string? text, Dictionary<string, Entry> entries)
    {
        if (text is null)
        {
            return null;
        }

        if (text.Length > MaxChars)
        {
            return string.Create(CultureInfo.InvariantCulture, $"it is longer than {MaxChars} characters");
        }

        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = MaxDepth });
            return ReadPackages(document.RootElement, entries);
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException)
        {
            return "it is not valid JSON";
        }
    }

    private static string? ReadPackages(JsonElement root, Dictionary<string, Entry> entries)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return NotALock("the document is not an object");
        }

        if (!root.TryGetProperty("lockfileVersion", out var versionElement))
        {
            return NotALock("lockfileVersion is missing");
        }

        if (versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out var version))
        {
            return NotALock("lockfileVersion is not a number");
        }

        if (version is not (2 or 3))
        {
            return string.Create(CultureInfo.InvariantCulture, $"lockfileVersion {version} is not supported, only 2 and 3 are");
        }

        if (!root.TryGetProperty("packages", out var packages))
        {
            return NotALock("packages is missing");
        }

        if (packages.ValueKind != JsonValueKind.Object)
        {
            return NotALock("packages is not an object");
        }

        foreach (var package in packages.EnumerateObject())
        {
            var name = DisplayNameOf(package.Name);
            if (name is null)
            {
                continue;
            }

            if (SafetyProblem(name, "name") is { } unsafeName)
            {
                return unsafeName;
            }

            if (package.Value.ValueKind != JsonValueKind.Object)
            {
                return NotALock("a package entry is not an object");
            }

            if (TextOf(package.Value, "version", out var packageVersion) is { } versionProblem)
            {
                return versionProblem;
            }

            if (packageVersion is not null && SafetyProblem(packageVersion, "version") is { } unsafeVersion)
            {
                return unsafeVersion;
            }

            if (TextOf(package.Value, "resolved", out var resolved) is { } resolvedProblem)
            {
                return resolvedProblem;
            }

            if (TextOf(package.Value, "integrity", out var integrity) is { } integrityProblem)
            {
                return integrityProblem;
            }

            entries[package.Name] = new Entry(packageVersion, resolved, integrity);
        }

        return null;
    }

    /// <summary>Two keys that share a display name do not get it and show in full.</summary>
    private static Dictionary<string, string> DisplayNames(Dictionary<string, Entry> was, Dictionary<string, Entry> now)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var keys = was.Keys.Union(now.Keys, StringComparer.Ordinal);
        foreach (var group in keys.GroupBy(DisplayNameOf, StringComparer.Ordinal))
        {
            foreach (var key in group)
            {
                names[key] = group.Key is { } display && group.Count() == 1 ? display : key;
            }
        }

        return names;
    }

    private static string? DisplayNameOf(string key)
    {
        if (key.StartsWith(PackagePrefix, StringComparison.Ordinal))
        {
            return key[PackagePrefix.Length..];
        }

        return key.Contains(NestedPrefix, StringComparison.Ordinal) ? key : null;
    }

    /// <summary>
    /// Returns null with text set to the string of the member, or to null when the member is missing or null.
    /// Returns the problem of any other value.
    /// </summary>
    private static string? TextOf(JsonElement package, string member, out string? text)
    {
        text = null;
        if (!package.TryGetProperty(member, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return NotALock($"a package {member} is not a string");
        }

        text = value.GetString();
        return null;
    }

    private static string? SafetyProblem(string text, string what)
    {
        if (text.Length == 0)
        {
            return NotALock($"a package {what} is empty");
        }

        if (text.Length > MaxNameChars)
        {
            return NotALock(string.Create(
                CultureInfo.InvariantCulture, $"a package name or version is longer than {MaxNameChars} characters"));
        }

        if (text.Any(IsUnsafe))
        {
            return NotALock("a package name or version holds a space or a control character");
        }

        return null;
    }

    private static bool IsUnsafe(char character) =>
        char.IsWhiteSpace(character)
        || char.IsControl(character)
        || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.Format or UnicodeCategory.Surrogate;

    private static string NotALock(string rule) => "it is not an npm lock file, " + rule;

    private sealed record Entry(string? Version, string? Resolved, string? Integrity);
}
