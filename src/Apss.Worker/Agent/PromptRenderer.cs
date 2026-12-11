using System.Text.RegularExpressions;

namespace Apss.Worker.Agent;

public static class PromptRenderer
{
    private static readonly Regex Placeholder = new(@"\{\{([a-z_]+)\}\}", RegexOptions.CultureInvariant);

    public static string Render(string template, IReadOnlyDictionary<string, string> values)
    {
        var used = new HashSet<string>();
        var rendered = Placeholder.Replace(template, match =>
        {
            var name = match.Groups[1].Value;
            if (!values.TryGetValue(name, out var value))
            {
                throw new InvalidOperationException($"The template has the placeholder '{name}' but no value was given.");
            }

            used.Add(name);
            return value;
        });

        var unused = values.Keys.Where(name => !used.Contains(name)).Order().ToList();
        if (unused.Count > 0)
        {
            throw new InvalidOperationException(
                $"No placeholder in the template for the values: {string.Join(", ", unused)}.");
        }

        return rendered;
    }
}
