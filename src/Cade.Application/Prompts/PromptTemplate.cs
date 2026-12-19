using System.Text.RegularExpressions;
using Cade.Domain.Errors;

namespace Cade.Application.Prompts;

public sealed partial record PromptTemplate(string Text)
{
    public const int MaxPromptBytes = 120_000;

    public string Render(IPromptValues prompt)
    {
        var values = prompt.Values;
        var used = new HashSet<string>();
        var rendered = Placeholder().Replace(Text, match =>
        {
            var name = match.Groups[1].Value;
            if (!values.TryGetValue(name, out var value))
            {
                throw new InvalidInputException($"The template has the placeholder '{name}' but no value was given.");
            }

            used.Add(name);
            return value;
        });

        var unused = values.Keys.Where(name => !used.Contains(name)).Order().ToList();
        if (unused.Count > 0)
        {
            throw new InvalidInputException(
                $"No placeholder in the template for the values: {string.Join(", ", unused)}.");
        }

        return rendered;
    }

    [GeneratedRegex(@"\{\{([a-z_]+)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
