using System.Globalization;
using System.Text.Json;
using Cade.Application.Ports;
using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;

namespace Cade.Adapters.Local.PackageLocks;

internal sealed class NpmPackageLockReader : IPackageLockReader
{
    internal const int MaxChars = 16_000_000;

    private const int MaxDepth = 64;
    private const int MaxNameChars = 300;
    private const string PackagePrefix = "node_modules/";
    private const string NestedPrefix = "/node_modules/";

    public IReadOnlyList<PackageLockChange> Compare(string? before, string? after)
    {
        var was = Read(before);
        var now = Read(after);
        var ambiguous = was.Keys.Concat(now.Keys)
            .Distinct(StringComparer.Ordinal)
            .GroupBy(key => DisplayNameOf(key)!, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        string NameOf(string key) => DisplayNameOf(key) is { } display && !ambiguous.Contains(display) ? display : key;

        var changes = new List<PackageLockChange>();
        foreach (var (key, entry) in now)
        {
            if (!was.TryGetValue(key, out var old))
            {
                changes.Add(new PackageLockChange(NameOf(key), PackageLockChangeKind.Added, null, entry.Version));
            }
            else if (old.Version != entry.Version)
            {
                changes.Add(new PackageLockChange(NameOf(key), PackageLockChangeKind.VersionChanged, old.Version, entry.Version));
            }
            else if (old.Resolved != entry.Resolved || old.Integrity != entry.Integrity)
            {
                changes.Add(new PackageLockChange(NameOf(key), PackageLockChangeKind.SourceChanged, old.Version, entry.Version));
            }
        }

        changes.AddRange(was
            .Where(pair => !now.ContainsKey(pair.Key))
            .Select(pair => new PackageLockChange(NameOf(pair.Key), PackageLockChangeKind.Removed, pair.Value.Version, null)));
        return changes;
    }

    private static Dictionary<string, Entry> Read(string? text)
    {
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        if (text is null)
        {
            return entries;
        }

        if (text.Length > MaxChars)
        {
            throw Invalid(string.Create(CultureInfo.InvariantCulture, $"it is longer than {MaxChars} characters"));
        }

        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = MaxDepth });
            ReadPackages(document.RootElement, entries);
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException)
        {
            throw Invalid("it is not valid JSON", error);
        }

        return entries;
    }

    private static void ReadPackages(JsonElement root, Dictionary<string, Entry> entries)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw NotALock("the document is not an object");
        }

        if (!root.TryGetProperty("lockfileVersion", out var versionElement))
        {
            throw NotALock("lockfileVersion is missing");
        }

        if (versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out var version))
        {
            throw NotALock("lockfileVersion is not a number");
        }

        if (version is not (2 or 3))
        {
            throw Invalid(string.Create(CultureInfo.InvariantCulture, $"lockfileVersion {version} is not supported, only 2 and 3 are"));
        }

        if (!root.TryGetProperty("packages", out var packages))
        {
            throw NotALock("packages is missing");
        }

        if (packages.ValueKind != JsonValueKind.Object)
        {
            throw NotALock("packages is not an object");
        }

        foreach (var package in packages.EnumerateObject())
        {
            var name = DisplayNameOf(package.Name);
            if (name is null)
            {
                continue;
            }

            RequireSafe(name, "name");
            if (package.Value.ValueKind != JsonValueKind.Object)
            {
                throw NotALock("a package entry is not an object");
            }

            var packageVersion = TextOf(package.Value, "version");
            if (packageVersion is not null)
            {
                RequireSafe(packageVersion, "version");
            }

            entries[package.Name] = new Entry(packageVersion, TextOf(package.Value, "resolved"), TextOf(package.Value, "integrity"));
        }
    }

    private static string? DisplayNameOf(string key)
    {
        if (key.StartsWith(PackagePrefix, StringComparison.Ordinal))
        {
            return key[PackagePrefix.Length..];
        }

        return key.Contains(NestedPrefix, StringComparison.Ordinal) ? key : null;
    }

    private static string? TextOf(JsonElement package, string member)
    {
        if (!package.TryGetProperty(member, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : throw NotALock($"a package {member} is not a string");
    }

    private static void RequireSafe(string text, string what)
    {
        if (text.Length == 0)
        {
            throw NotALock($"a package {what} is empty");
        }

        if (text.Length > MaxNameChars)
        {
            throw NotALock(string.Create(CultureInfo.InvariantCulture, $"a package name or version is longer than {MaxNameChars} characters"));
        }

        if (text.Any(IsUnsafe))
        {
            throw NotALock("a package name or version holds a space or a control character");
        }
    }

    private static bool IsUnsafe(char character) =>
        char.IsWhiteSpace(character)
        || char.IsControl(character)
        || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.Format or UnicodeCategory.Surrogate;

    private static InvalidInputException NotALock(string rule) => Invalid("it is not an npm lock file, " + rule);

    private static InvalidInputException Invalid(string reason, Exception? inner = null) => new(reason, inner);

    private sealed record Entry(string? Version, string? Resolved, string? Integrity);
}
