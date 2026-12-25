using System.Reflection;
using System.Text.RegularExpressions;

namespace Cade.Tests.Architecture.Readability;

public sealed partial class TypeFileRuleTests
{
    private static readonly string[] GeneratedMarks =
    [
        "System.Runtime.CompilerServices.CompilerGeneratedAttribute",
        "System.CodeDom.Compiler.GeneratedCodeAttribute",
        "Microsoft.CodeAnalysis.EmbeddedAttribute",
    ];

    /// <summary>Keeps three rules, one type per file, the name of the file, and that the namespace equals the folder.</summary>
    [Fact]
    public void Every_type_has_a_file_named_for_it()
    {
        var offenders = ReadableProjects.Finished.SelectMany(FileOffendersOf).ToList();

        Assert.True(
            offenders.Count == 0,
            $"Types and files that do not match as <folder of the namespace>/<type>.cs: [{string.Join(", ", offenders)}].");
    }

    [Fact]
    public void A_type_is_nested_only_as_a_case_of_a_closed_hierarchy()
    {
        var offenders = ReadableProjects.Finished
            .SelectMany(project => WrittenTypesOf(project)
                .Where(type => type.IsNested && !IsCaseOfClosedHierarchy(type))
                .Select(type => $"{project}: {type.FullName}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "Nested types that are no case of an abstract outer type, each of which needs a file of its own: "
            + $"[{string.Join(", ", offenders)}].");
    }

    private static IEnumerable<string> FileOffendersOf(string project)
    {
        var expected = WrittenTypesOf(project)
            .Where(type => !type.IsNested)
            .ToLookup(type => ExpectedFileOf(project, type), type => type.FullName, StringComparer.Ordinal);
        var files = SourceFiles.FilesOf(project, ".cs").ToHashSet(StringComparer.Ordinal);

        var withoutFile = expected
            .Where(file => !files.Contains(file.Key))
            .Select(file => $"{string.Join(" and ", file)} has no file {file.Key}");
        var shared = expected
            .Where(file => files.Contains(file.Key) && file.Count() > 1)
            .Select(file => $"{file.Key} is the file of {string.Join(" and ", file)}");
        var withoutType = files
            .Where(file => !expected.Contains(file))
            .Select(file => $"{file} is the file of no type");
        return withoutFile.Concat(shared).Concat(withoutType).Order(StringComparer.Ordinal);
    }

    /// <summary>The assembly has the name of the project folder, which is also its root namespace.</summary>
    private static IEnumerable<Type> WrittenTypesOf(string project)
    {
        var root = Path.GetFileName(project);
        return Assembly.Load(new AssemblyName(root)).GetTypes().Where(type => IsProgram(type) || !IsGenerated(type, root));
    }

    /// <summary>Asked before the skip list, because the compiler marks the Program of top-level statements generated.</summary>
    private static bool IsProgram(Type type) =>
        type is { Namespace: null, Name: "Program", IsNested: false };

    private static bool IsGenerated(Type type, string root) =>
        type.GetCustomAttributesData().Any(attribute => GeneratedMarks.Contains(attribute.AttributeType.FullName))
        || (type.Name.StartsWith('<') && !FileLocalName().IsMatch(type.Name))
        || !(type.Namespace == root || (type.Namespace ?? string.Empty).StartsWith(root + ".", StringComparison.Ordinal));

    private static string ExpectedFileOf(string project, Type type)
    {
        var root = Path.GetFileName(project);
        var folders = (type.Namespace ?? root)[root.Length..].Replace('.', '/');
        var name = type.Name.Split('`')[0];
        return $"{project}{folders}/{name}.cs";
    }

    private static bool IsCaseOfClosedHierarchy(Type nested)
    {
        var outer = nested.DeclaringType!;
        return outer.IsAbstract && !outer.IsSealed && outer.IsAssignableFrom(nested);
    }

    /// <summary>
    /// The name the compiler gives a file-local type.
    /// A person can have written such a type, so the name alone does not skip it.
    /// </summary>
    [GeneratedRegex("^<[^>]*>F[0-9A-F]{64}__")]
    private static partial Regex FileLocalName();
}
