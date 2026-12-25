using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Cade.Adapters.Local.Harness.Policy;
using Cade.Adapters.Local.Harness.Sidecars;
using Cade.Adapters.Local.Harness.Verification;
using Cade.Application.Policy;
using Cade.Application.Sandbox;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Diff;
using Cade.Application.Verification.Ladder;
using Cade.Domain;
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
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RefuseNullListElements } },
    };

    public static VerificationRules ParseVerification(string project, string path, string json)
    {
        var document = Deserialize<VerificationDocument>(path, json);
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

        return new VerificationRules(
            Project: project,
            Checks: verifiers,
            Architecture: architecture,
            TestFiles: Globs(path, document.TestFiles),
            SizeLimit: new SizeLimit(
                ProductionFiles: size.ProductionFiles,
                ProductionLines: size.ProductionLines,
                TestFiles: size.TestFiles,
                TestLines: size.TestLines,
                Ignored: Globs(path, size.Ignored)),
            Integrity: new IntegrityRules(
                TestCaseMarkers: integrity.TestCaseMarkers,
                SkipMarkers: integrity.SkipMarkers,
                AssertionMarkers: integrity.AssertionMarkers,
                ConfigFiles: Globs(path, integrity.ConfigFiles)),
            Specification: document.Specification is null ? null : Specification(path, document.Specification),
            Review: new ReviewDiffRules(
                ShownInFull: Globs(path, document.Review.ShownInFull),
                NotShown: Globs(path, document.Review.NotShown),
                PackageLocks: Globs(path, document.Review.PackageLocks)));
    }

    public static ProjectPolicy ParsePolicy(string path, string json)
    {
        var document = Deserialize<PolicyDocument>(path, json);
        var neverAlone = NeverAloneRules(path, document.NeverAlone);
        var routine = RoutineCategories(path, document.Routine);

        var fallback = document.DefaultCategory;
        if (!Slug.TryParse(fallback, out _) || NeverAloneCategory.All.Contains(fallback))
        {
            throw Invalid(path, $"defaultCategory '{fallback}' must be lowercase words joined by '-' and not a never-alone name");
        }

        return new ProjectPolicy(
            neverAlone, routine, fallback, ExternalReviewers(path, document.ExternalReviewers),
            SelfStart(path, document.SelfStart));
    }

    public static IReadOnlyList<SidecarDefinition> ParseSidecars(string path, string json)
    {
        var document = Deserialize<SidecarsDocument>(path, json);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var variables = new HashSet<string>(StringComparer.Ordinal);
        var sidecars = new List<SidecarDefinition>();
        foreach (var sidecar in document.Sidecars)
        {
            sidecars.Add(Sidecar(path: path, document: sidecar, names: names, variables: variables));
        }

        return sidecars;
    }

    internal static T Deserialize<T>(string path, string json)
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

    internal static InvalidInputException Invalid(string path, string rule) => new($"Harness file '{path}' is invalid, {rule}.");

    /// <summary>
    /// A modifier and not a converter, because a converter for a list reads the elements itself.
    /// The serializer then loses the JSON path of every error inside an element.
    /// </summary>
    private static void RefuseNullListElements(JsonTypeInfo typeInfo)
    {
        foreach (var property in typeInfo.Properties)
        {
            if (property.Set is { } set && IsList(property.PropertyType))
            {
                property.Set = (document, list) => set(document, NonNullElements(list));
            }
        }
    }

    private static bool IsList(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);

    /// <summary>
    /// The JsonException has no message, so the serializer writes its own, which names the list type and its JSON path.
    /// </summary>
    private static object? NonNullElements(object? list) =>
        list is IList elements && elements.Contains(null) ? throw new JsonException() : list;

    private static List<CheckCommand> Checks(string path, List<CheckDocument> documents, HashSet<string> names)
    {
        var checks = new List<CheckCommand>();
        foreach (var check in documents)
        {
            if (!Slug.TryParse(check.Name, out _) || check.Name.Length > MaxCheckNameLength)
            {
                throw Invalid(path,
                    $"check name '{check.Name}' must be lowercase words joined by '-' "
                    + $"and at most {MaxCheckNameLength} characters");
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

    private static List<NeverAloneRule> NeverAloneRules(string path, List<NeverAloneDocument> documents)
    {
        var categories = new HashSet<string>(StringComparer.Ordinal);
        var rules = new List<NeverAloneRule>();
        foreach (var rule in documents)
        {
            if (!NeverAloneCategory.Configurable.Contains(rule.Category))
            {
                throw Invalid(path,
                    $"category '{rule.Category}' does not take paths, the categories that do are "
                    + $"{string.Join(", ", NeverAloneCategory.Configurable)}");
            }

            if (!categories.Add(rule.Category))
            {
                throw Invalid(path, $"category '{rule.Category}' is listed twice");
            }

            if (rule.Paths.Count == 0)
            {
                throw Invalid(path, $"category '{rule.Category}' needs at least one path");
            }

            rules.Add(new NeverAloneRule(rule.Category, Globs(path, rule.Paths)));
        }

        return rules;
    }

    private static List<RoutineCategory> RoutineCategories(string path, List<RoutineDocument> documents)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var categories = new List<RoutineCategory>();
        foreach (var category in documents)
        {
            var name = category.Name;
            if (!Slug.TryParse(name, out _))
            {
                throw Invalid(path, $"routine category '{name}' must be lowercase words joined by '-'");
            }

            if (NeverAloneCategory.All.Contains(name))
            {
                throw Invalid(path, $"routine category '{name}' uses a never-alone name");
            }

            if (!names.Add(name))
            {
                throw Invalid(path, $"routine category '{name}' is listed twice");
            }

            var kinds = category.Kinds.Select(kind => RoutineKind(path: path, name: name, kind: kind)).ToList();
            if (category.MaxLines < 1)
            {
                throw Invalid(path, $"routine category '{name}' maxLines must be at least 1");
            }

            if (category.Labels.Any(string.IsNullOrWhiteSpace))
            {
                throw Invalid(path, $"routine category '{name}' has an empty label");
            }

            if (category.OnlyPaths.Count == 0 && kinds.Count == 0 && category.Labels.Count == 0 && category.MaxLines is null)
            {
                throw Invalid(path, $"routine category '{name}' needs at least one condition");
            }

            categories.Add(new RoutineCategory(name, Globs(path, category.OnlyPaths), kinds, category.Labels, category.MaxLines));
        }

        return categories;
    }

    private static List<long> ExternalReviewers(string path, List<long> ids)
    {
        var listed = new HashSet<long>();
        foreach (var id in ids)
        {
            if (id < 1)
            {
                throw Invalid(path, $"externalReviewers id {id} must be at least 1");
            }

            if (!listed.Add(id))
            {
                throw Invalid(path, $"externalReviewers id {id} is listed twice");
            }
        }

        return ids;
    }

    private static SelfStartGate SelfStart(string path, SelfStartDocument? document) => document switch
    {
        null => SelfStartGate.Default,
        SelfStartDocument.Open => new SelfStartGate.Open(),
        SelfStartDocument.Thresholds { MinimumPullRequests: < 1 } =>
            throw Invalid(path, "selfStart minimumPullRequests must be at least 1"),
        SelfStartDocument.Thresholds { MinimumMergedAsIsPercent: < 1 or > 100 } =>
            throw Invalid(path, "selfStart minimumMergedAsIsPercent must be between 1 and 100"),
        SelfStartDocument.Thresholds thresholds => new SelfStartGate.Thresholds(
            MinimumPullRequests: thresholds.MinimumPullRequests,
            MinimumMergedAsIsPercent: thresholds.MinimumMergedAsIsPercent),
        _ => throw new ArgumentOutOfRangeException(nameof(document), document, "Unknown self-start document."),
    };

    private static TaskKind RoutineKind(string path, string name, string kind) =>
        TaskKindNames.TryParse(kind, out var parsed) && parsed != TaskKind.Epic
            ? parsed
            : throw Invalid(path, $"routine category '{name}' kind '{kind}' must be one of spec, feature, fix, chore");

    /// <summary>
    /// <see cref="RejectNulls"/> checks the environment values, because RespectNullableAnnotations checks no dictionary value.
    /// </summary>
    private static SidecarDefinition Sidecar(
        string path, SidecarDocument document, HashSet<string> names, HashSet<string> variables)
    {
        var name = document.Name;
        if (!Slug.TryParse(name, out _))
        {
            throw Invalid(path, $"sidecar name '{name}' must be lowercase words joined by '-'");
        }

        if (!names.Add(name))
        {
            throw Invalid(path, $"sidecar name '{name}' is used twice");
        }

        RejectNulls(path, $"sidecar '{name}' environment", document.Environment.Values);
        var image = ImageWithTag(document.Image) ?? throw Invalid(path, $"sidecar '{name}' image must name a tag");
        if (document.Ready.Count == 0)
        {
            throw Invalid(path, $"sidecar '{name}' needs a ready command");
        }

        if (document.Tmpfs.Any(target => !target.StartsWith('/')))
        {
            throw Invalid(path, $"sidecar '{name}' tmpfs paths must be absolute");
        }

        if (document.MemoryBytes < 1 || !(document.Cpus > 0))
        {
            throw Invalid(path, $"sidecar '{name}' needs memoryBytes and cpus above 0");
        }

        var variable = document.Connection.Variable;
        if (!IsVariableName(variable))
        {
            throw Invalid(path, $"sidecar '{name}' variable {VariableNameRule()}");
        }

        if (!variables.Add(variable))
        {
            throw Invalid(path, $"variable '{variable}' is used twice");
        }

        return new SidecarDefinition(
            Name: name,
            Image: image,
            Environment: document.Environment,
            Ready: document.Ready,
            Tmpfs: document.Tmpfs,
            Limits: new ResourceLimits(document.MemoryBytes, document.Cpus),
            ConnectionVariable: variable,
            ConnectionValue: document.Connection.Value);
    }

    private static void RejectNulls(string path, string list, IEnumerable<object?> entries)
    {
        if (entries.Any(entry => entry is null))
        {
            throw Invalid(path, $"{list} must not hold null");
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

    private static string VariableNameRule() =>
        $"must be upper-case letters, digits and '_' and must not start with {Alternatives(ReservedPrefixes)} "
        + $"or end with {Alternatives(ReservedSuffixes)} and must not be {Alternatives(ReservedNames)}";

    private static string Alternatives(string[] words) =>
        words.Length > 1 ? $"{string.Join(", ", words[..^1])} or {words[^1]}" : string.Concat(words);
}
