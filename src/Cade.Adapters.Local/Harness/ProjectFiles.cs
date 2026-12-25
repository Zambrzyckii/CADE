using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;

namespace Cade.Adapters.Local.Harness;

internal static class ProjectFiles
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RefuseNullListElements } },
    };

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

    internal static List<PathGlob> Globs(string path, List<string> patterns)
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
}
