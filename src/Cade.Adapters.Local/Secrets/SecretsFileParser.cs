namespace Cade.Adapters.Local.Secrets;

internal static class SecretsFileParser
{
    public static IReadOnlyList<KeyValuePair<string, string>> Parse(IEnumerable<string> lines)
    {
        var pairs = new List<KeyValuePair<string, string>>();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            var separator = line.IndexOf('=');
            if (line.Length == 0 || line[0] == '#' || separator < 0)
            {
                continue;
            }

            pairs.Add(new(line[..separator].Trim(), Unquote(line[(separator + 1)..].Trim())));
        }

        return pairs;
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
}
