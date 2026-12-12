namespace Cade.Adapters.Local.Secrets;

internal static class SecretsFileParser
{
    public static IReadOnlyList<SecretsFileEntry> Parse(IEnumerable<string> lines)
    {
        var entries = new List<SecretsFileEntry>();
        var number = 0;
        foreach (var raw in lines)
        {
            number++;
            var line = raw.Trim();
            var separator = line.IndexOf('=');
            if (line.Length == 0 || line[0] == '#' || separator < 0)
            {
                continue;
            }

            entries.Add(new(number, line[..separator].Trim(), Unquote(line[(separator + 1)..].Trim())));
        }

        return entries;
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
}
