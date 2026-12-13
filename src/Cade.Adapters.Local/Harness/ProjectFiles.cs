using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Application.Sandbox;
using Cade.Application.Verification;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Adapters.Local.Harness;

internal static class ProjectFiles
{
    private const int MaxCheckNameLength = 40;
    private const int MaxTimeoutSeconds = 7200;

    private static readonly string[] ReservedPrefixes = ["CADE_", "CLAUDE_", "ANTHROPIC_"];
    private static readonly string[] ReservedSuffixes = ["_PROXY"];
    private static readonly string[] ReservedNames = ["BASH_DEFAULT_TIMEOUT_MS", "BASH_MAX_TIMEOUT_MS"];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    public static ProjectVerification ParseVerification(string project, string path, string json)
    {
        var document = Deserialize<VerificationDocument>(path, json);
        RejectNullEntries(path, document);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var verifiers = Checks(path, document.Verifiers, names);
        if (verifiers.Count == 0)
        {
            throw Invalid(path, "verifiers must hold at least one check");
        }

        var architecture = Checks(path, document.Architecture, names);
        var size = document.SizeLimit;
        if (new[] { size.ProductionFiles, size.ProductionLines, size.TestFiles, size.TestLines }.Any(value => value < 1))
        {
            throw Invalid(path, "sizeLimit values must be at least 1");
        }

        var integrity = document.Integrity;
        RejectEmptyMarkers(path, "testCaseMarkers", integrity.TestCaseMarkers);
        RejectEmptyMarkers(path, "skipMarkers", integrity.SkipMarkers);
        RejectEmptyMarkers(path, "assertionMarkers", integrity.AssertionMarkers);

        return new ProjectVerification(
            project,
            verifiers,
            architecture,
            Globs(path, document.TestFiles),
            new SizeLimit(size.ProductionFiles, size.ProductionLines, size.TestFiles, size.TestLines, Globs(path, size.Ignored)),
            new IntegrityRules(integrity.TestCaseMarkers, integrity.SkipMarkers, integrity.AssertionMarkers, Globs(path, integrity.ConfigFiles)),
            document.Specification is null ? null : Specification(path, document.Specification));
    }

    public static IReadOnlyList<SidecarDefinition> ParseSidecars(string path, string json)
    {
        var document = Deserialize<SidecarsDocument>(path, json);
        RejectNulls(path, "sidecars", document.Sidecars);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var variables = new HashSet<string>(StringComparer.Ordinal);
        var sidecars = new List<SidecarDefinition>();
        foreach (var sidecar in document.Sidecars)
        {
            var name = sidecar.Name;
            if (!TaskId.TryParse(name, out _))
            {
                throw Invalid(path, $"sidecar name '{name}' must be lowercase words joined by '-'");
            }

            if (!names.Add(name))
            {
                throw Invalid(path, $"sidecar name '{name}' is used twice");
            }

            RejectNulls(path, $"sidecar '{name}' ready", sidecar.Ready);
            RejectNulls(path, $"sidecar '{name}' tmpfs", sidecar.Tmpfs);
            RejectNulls(path, $"sidecar '{name}' environment", sidecar.Environment.Values);
            var image = ImageWithTag(sidecar.Image) ?? throw Invalid(path, $"sidecar '{name}' image must name a tag");
            if (sidecar.Ready.Count == 0)
            {
                throw Invalid(path, $"sidecar '{name}' needs a ready command");
            }

            if (sidecar.Tmpfs.Any(target => !target.StartsWith('/')))
            {
                throw Invalid(path, $"sidecar '{name}' tmpfs paths must be absolute");
            }

            if (sidecar.MemoryBytes < 1 || !(sidecar.Cpus > 0))
            {
                throw Invalid(path, $"sidecar '{name}' needs memoryBytes and cpus above 0");
            }

            var variable = sidecar.Connection.Variable;
            if (!IsVariableName(variable))
            {
                throw Invalid(path,
                    $"sidecar '{name}' variable must be upper-case letters, digits and '_' and must not start with CADE_, CLAUDE_ or ANTHROPIC_ or end with _PROXY and must not be BASH_DEFAULT_TIMEOUT_MS or BASH_MAX_TIMEOUT_MS");
            }

            if (!variables.Add(variable))
            {
                throw Invalid(path, $"variable '{variable}' is used twice");
            }

            sidecars.Add(new SidecarDefinition(
                name, image, sidecar.Environment, sidecar.Ready, sidecar.Tmpfs,
                new ResourceLimits(sidecar.MemoryBytes, sidecar.Cpus), variable, sidecar.Connection.Value));
        }

        return sidecars;
    }

    private static T Deserialize<T>(string path, string json)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options)
                ?? throw Invalid(path, "it is not valid JSON: the document must be an object");
        }
        catch (JsonException error)
        {
            throw Invalid(path, $"it is not valid JSON: {error.Message.TrimEnd('.')}");
        }
    }

    private static void RejectNullEntries(string path, VerificationDocument document)
    {
        RejectNulls(path, "verifiers", document.Verifiers);
        RejectNulls(path, "architecture", document.Architecture);
        RejectNulls(path, "testFiles", document.TestFiles);
        RejectNulls(path, "ignored", document.SizeLimit.Ignored);
        RejectNulls(path, "testCaseMarkers", document.Integrity.TestCaseMarkers);
        RejectNulls(path, "skipMarkers", document.Integrity.SkipMarkers);
        RejectNulls(path, "assertionMarkers", document.Integrity.AssertionMarkers);
        RejectNulls(path, "configFiles", document.Integrity.ConfigFiles);
        if (document.Specification is not null)
        {
            RejectNulls(path, "scenarios", document.Specification.Scenarios);
            RejectNulls(path, "driver", document.Specification.Driver);
        }
    }

    private static void RejectNulls(string path, string list, IEnumerable<object?> entries)
    {
        if (entries.Any(entry => entry is null))
        {
            throw Invalid(path, $"{list} must not hold null");
        }
    }

    private static List<CheckCommand> Checks(string path, List<CheckDocument> documents, HashSet<string> names)
    {
        var checks = new List<CheckCommand>();
        foreach (var check in documents)
        {
            if (!TaskId.TryParse(check.Name, out _) || check.Name.Length > MaxCheckNameLength)
            {
                throw Invalid(path, $"check name '{check.Name}' must be lowercase words joined by '-' and at most {MaxCheckNameLength} characters");
            }

            if (!names.Add(check.Name))
            {
                throw Invalid(path, $"check name '{check.Name}' is used twice");
            }

            if (string.IsNullOrWhiteSpace(check.Run))
            {
                throw Invalid(path, $"check '{check.Name}' needs a run command");
            }

            if (check.TimeoutSeconds is < 1 or > MaxTimeoutSeconds)
            {
                throw Invalid(path, $"check '{check.Name}' timeoutSeconds must be between 1 and {MaxTimeoutSeconds}");
            }

            checks.Add(new CheckCommand(check.Name, check.Run, check.TimeoutSeconds));
        }

        return checks;
    }

    private static SpecificationRules Specification(string path, SpecificationDocument document)
    {
        var pending = document.PendingFile;
        if (pending.Length == 0 || pending.StartsWith('/') || pending.Contains('\\') || pending.Split('/').Contains(".."))
        {
            throw Invalid(path, "specification pendingFile must be a relative path without '..'");
        }

        var scenarios = Globs(path, document.Scenarios);
        var driver = Globs(path, document.Driver);
        if (scenarios.Concat(driver).Any(glob => glob.Matches(pending)))
        {
            throw Invalid(path, "specification pendingFile must not match a scenario or driver pattern");
        }

        return new SpecificationRules(scenarios, driver, pending);
    }

    private static void RejectEmptyMarkers(string path, string list, List<string> markers)
    {
        if (markers.Any(marker => marker.Length == 0))
        {
            throw Invalid(path, $"{list} must not hold an empty marker");
        }
    }

    private static List<PathGlob> Globs(string path, List<string> patterns)
    {
        try
        {
            return patterns.Select(PathGlob.Parse).ToList();
        }
        catch (InvalidInputException error)
        {
            throw Invalid(path, error.Message.TrimEnd('.'));
        }
    }

    private static ImageReference? ImageWithTag(string value)
    {
        try
        {
            var image = ImageReference.Parse(value);
            return string.IsNullOrEmpty(image.Tag) ? null : image;
        }
        catch (InvalidInputException)
        {
            return null;
        }
    }

    private static bool IsVariableName(string name) =>
        name.Length > 0
        && name.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')
        && !ReservedPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))
        && !ReservedSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal))
        && !ReservedNames.Contains(name);

    private static InvalidInputException Invalid(string path, string rule) => new($"Harness file '{path}' is invalid, {rule}.");
}
