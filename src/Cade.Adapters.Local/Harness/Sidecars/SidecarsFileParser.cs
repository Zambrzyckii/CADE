using Cade.Application.Sandbox;
using Cade.Application.Verification;
using Cade.Domain;
using Cade.Domain.Errors;
using static Cade.Adapters.Local.Harness.ProjectFiles;

namespace Cade.Adapters.Local.Harness.Sidecars;

internal static class SidecarsFileParser
{
    private static readonly string[] ReservedPrefixes = ["CADE_", "CLAUDE_", "ANTHROPIC_"];
    private static readonly string[] ReservedSuffixes = ["_PROXY"];
    private static readonly string[] ReservedNames = ["BASH_DEFAULT_TIMEOUT_MS", "BASH_MAX_TIMEOUT_MS"];

    public static IReadOnlyList<SidecarDefinition> Parse(string path, string json)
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

    // RejectNulls checks the environment values, because RespectNullableAnnotations checks no dictionary value.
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

    private static bool IsVariableName(string name)
    {
        if (name.Length == 0)
        {
            return false;
        }

        if (!name.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))
        {
            return false;
        }

        if (ReservedPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
        {
            return false;
        }

        if (ReservedSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal)))
        {
            return false;
        }

        return !ReservedNames.Contains(name);
    }

    private static string VariableNameRule() =>
        $"must be upper-case letters, digits and '_' and must not start with {Alternatives(ReservedPrefixes)} "
        + $"or end with {Alternatives(ReservedSuffixes)} and must not be {Alternatives(ReservedNames)}";

    private static string Alternatives(string[] words) =>
        words.Length > 1 ? $"{string.Join(", ", words[..^1])} or {words[^1]}" : string.Concat(words);
}
